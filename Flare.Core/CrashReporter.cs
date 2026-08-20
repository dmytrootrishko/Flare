using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;

namespace Flare.Core;

public sealed class CrashReporter
{
	private const string ReportExt = ".txt";
	private const string SendingExt = ".sending";
	private const int HeadlineMaxLength = 256;
	private static readonly TimeSpan LeaseTimeout = TimeSpan.FromMinutes(5);
	private static readonly string FlareVersion = Safe(() => VersionOf(typeof(CrashReporter).Assembly));

	private static CrashReporter? _instance = null;
	private static bool _globalHandlersInitialized = false;
	private static readonly Lock gate = new();

	private readonly SemaphoreSlim flushGate = new(1, 1);
	private readonly Queue<string> breadcrumbs = new();

	public CrashReporter(CrashReporterOptions options)
	{
		ArgumentNullException.ThrowIfNull(options);
		options.Validate();
		Options = options;
		Directory.CreateDirectory(options.ReportDirectory);
	}

	public CrashReporterOptions Options { get; }

	public static CrashReporter Instance => _instance
		?? throw new InvalidOperationException("CrashReporter is not initialized. Call CrashReporter.Configure() first.");

	public static CrashReporter Configure(Action<CrashReporterOptions> configure)
	{
		ArgumentNullException.ThrowIfNull(configure);
		var options = new CrashReporterOptions();
		configure(options);
		_instance = new CrashReporter(options);
		return Instance;
	}

	public CrashReporter InitializeGlobalHandlers()
	{
		lock (gate)
		{
			if (_globalHandlersInitialized)
				return this;

			_globalHandlersInitialized = true;
		}

		AppDomain.CurrentDomain.UnhandledException += (s, e) =>
		{
			if (e.ExceptionObject is Exception exception)
				Capture(exception);
		};

		TaskScheduler.UnobservedTaskException += (s, e) =>
		{
			Capture(e.Exception);
			e.SetObserved();
		};

		return this;
	}

	public void AddBreadcrumb(string message)
	{
		if (string.IsNullOrWhiteSpace(message) || Options.MaxBreadcrumbs == 0)
			return;

		string line = message;
		if (Options.IsWriteTimestampToBreadcrumbs)
			line = DateTime.Now.ToString("[HH:mm:ss]", CultureInfo.InvariantCulture) + " " + line;

		lock (gate)
		{
			if (breadcrumbs.Count >= Options.MaxBreadcrumbs)
				breadcrumbs.Dequeue();
			breadcrumbs.Enqueue(line);
		}
	}

	public void AddContext(string key, string value)
	{
		if (string.IsNullOrWhiteSpace(key))
			return;

		lock (gate)
		{
			Options.Context[key] = value ?? "";
		}
	}

	public string? Capture(Exception exception, string? userComment = null)
	{
		try
		{
			return Store(Build(exception).WithUserComment(userComment));
		}
		catch (Exception e)
		{
			Log("Failed to store crash report", e);
			return null;
		}
	}

	public async Task<bool> CaptureInteractiveAsync(Exception exception, CancellationToken cancellationToken = default)
	{
		CrashReport report;

		try
		{
			report = Build(exception);
		}
		catch (Exception e)
		{
			Log("Failed to build crash report", e);
			return false;
		}

		var decision = UserDecision.Send();

		if (Options.Dialog != null)
		{
			try
			{
				decision = await Options.Dialog.AskAsync(report, cancellationToken).ConfigureAwait(false);
			}
			catch (Exception e)
			{
				Log("Crash dialog failed", e);
			}
		}

		if (!decision.IsSend)
			return false;

		try
		{
			Store(report.WithUserComment(decision.Comment));
			return true;
		}
		catch (Exception e)
		{
			Log("Failed to store crash report", e);
			return false;
		}
	}

	public async Task<int> FlushAsync(CancellationToken cancellationToken = default)
	{
		if (Options.Transport == null)
			return 0;

		if (!await flushGate.WaitAsync(0, cancellationToken).ConfigureAwait(false))
			return 0;

		var sent = 0;

		try
		{
			try
			{
				foreach (var file in GetFiles(SendingExt))
				{
					if (DateTime.Now - File.GetLastWriteTime(file) < LeaseTimeout)
						continue;

					ReleaseLease(file, file[..^SendingExt.Length]);
				}
			}
			catch (Exception e)
			{
				Log("Failed to reclaim abandoned crash reports", e);
			}

			foreach (var file in GetFiles(ReportExt))
			{
				cancellationToken.ThrowIfCancellationRequested();

				var sendingFile = file + SendingExt;
				try
				{
					File.Move(file, sendingFile);
					File.SetLastWriteTime(sendingFile, DateTime.Now);
				}
				catch (Exception e) when (e is IOException or UnauthorizedAccessException)
				{
					continue;
				}

				try
				{
					var text = await File.ReadAllTextAsync(sendingFile, cancellationToken).ConfigureAwait(false);
					var report = CrashReport.Parse(text, Path.GetFileName(file));

					await Options.Transport.SendAsync(report, cancellationToken).ConfigureAwait(false);

					File.Delete(sendingFile);
					sent++;
				}
				catch (Exception e)
				{
					ReleaseLease(sendingFile, file);

					if (e is OperationCanceledException)
						throw;

					Log($"Failed to send crash report '{Path.GetFileName(file)}'", e);
					break;
				}
			}
		}
		catch (OperationCanceledException)
		{
			throw;
		}
		catch (Exception e)
		{
			Log("Crash report flush failed", e);
		}
		finally
		{
			flushGate.Release();
		}

		return sent;
	}

	public CrashReport Build(Exception exception)
	{
		KeyValuePair<string, string>[] context;
		string[] trail;

		lock (gate)
		{
			context = Options.Context.ToArray();
			trail = breadcrumbs.ToArray();
		}

		var version = Safe(() => Assembly.GetEntryAssembly()?.GetName().Version?.ToString());
		var timestamp = Safe(() => DateTimeOffset.Now.ToString("yyyy-MM-dd HH:mm:ss zzz", CultureInfo.InvariantCulture));

		var summary = new StringBuilder(512);
		Line(summary, "Application", Options.ApplicationName);
		Line(summary, "Version", version);
		Line(summary, "Timestamp", timestamp);
		Line(summary, "OS", Safe(() => GetOSVersion()));
		Line(summary, "Runtime", Safe(() => RuntimeInformation.FrameworkDescription));

		if (Options.IncludeFlareVersion)
		{
			Line(summary, "Flare", FlareVersion);
			Line(summary, "Transport", GetComponentVersion(Options.Transport));
			Line(summary, "Dialog", GetComponentVersion(Options.Dialog));
		}

		if (Options.IncludeCultureInfo)
			Line(summary, "Culture", Safe(() => CultureInfo.CurrentCulture.Name));

		if (Options.IncludeMachineName)
			Line(summary, "Machine", Safe(() => Environment.MachineName));

		if (Options.IncludeUserName)
			Line(summary, "User", Safe(() => Environment.UserName));

		foreach (var pair in context)
			Line(summary, pair.Key, pair.Value);

		Line(summary, "Exception", Headline(exception));

		var details = new StringBuilder(2048);
		details.Append(Options.ApplicationName).Append(' ').Append(version)
			   .Append("  —  ").AppendLine(timestamp);

		if (trail.Length > 0)
		{
			details.AppendLine().AppendLine("---------- Breadcrumbs ----------");
			foreach (var item in trail)
				details.AppendLine(item);
		}

		details.AppendLine().AppendLine("---------- Exception ----------");

		try
		{
			details.AppendLine(exception?.ToString() ?? "<null>");
		}
		catch (Exception e)
		{
			details.AppendLine($"<could not format exception: {e.GetType().Name}>");
		}

		return new CrashReport(summary.ToString().TrimEnd(), details.ToString(), NewFileName());
	}

	private string Store(CrashReport report)
	{
		Directory.CreateDirectory(Options.ReportDirectory);
		var text = report.ToString();

		for (var attempt = 0; ; attempt++)
		{
			var path = Path.Combine(Options.ReportDirectory, attempt == 0 ? report.FileName : NewFileName());

			try
			{
				using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
				using var writer = new StreamWriter(stream, Encoding.UTF8);
				writer.Write(text);
			}
			catch (IOException) when (attempt < 5 && File.Exists(path))
			{
				continue;
			}

			Trim();
			return path;
		}
	}

	private void Trim()
	{
		try
		{
			var files = GetFiles(ReportExt);
			var excess = files.Length - Options.MaxStoredReports;

			for (var i = 0; i < excess; i++)
				File.Delete(files[i]);
		}
		catch (Exception e)
		{
			Log("Failed to trim stored crash reports", e);
		}
	}

	private string[] GetFiles(string ext)
	{
		if (!Directory.Exists(Options.ReportDirectory))
			return [];

		return Directory.GetFiles(Options.ReportDirectory, "*" + ext)
			.Where(f => f.EndsWith(ext, StringComparison.OrdinalIgnoreCase))
			.Order(StringComparer.Ordinal)
			.ToArray();
	}

	private void ReleaseLease(string leased, string path)
	{
		try
		{
			if (File.Exists(leased) && !File.Exists(path))
				File.Move(leased, path);
		}
		catch (Exception e)
		{
			Log("Failed to release a crash report lease", e);
		}
	}

	private void Log(string message, Exception? exception = null)
	{
		try
		{
			Options.OnInnerError?.Invoke(message, exception);
			Debug.WriteLine($"[Flare] {message}{(exception is null ? "" : ": " + exception)}");
		}
		catch { }
	}

	private static string Safe(Func<string?> value)
	{
		try
		{
			string? str = value();
			if (string.IsNullOrWhiteSpace(str))
				return "unknown";
			return str;
		}
		catch
		{
			return "unavailable";
		}
	}

	private static void Line(StringBuilder builder, string label, string? value)
	{
		builder.Append(label).Append(": ").AppendLine(string.IsNullOrEmpty(value) ? "unknown" : value);
	}

	private static string Headline(Exception? exception)
	{
		try
		{
			if (exception is null)
				return "<null>";

			var text = $"{exception.GetType().FullName}: {exception.Message}";
			var span = text.AsSpan();
			var lineBreak = span.IndexOfAny('\r', '\n');

			if (lineBreak >= 0)
				span = span[..lineBreak];

			return span.Length > HeadlineMaxLength
				? string.Concat(span[..HeadlineMaxLength], "…")
				: span.ToString();
		}
		catch
		{
			return "unavailable";
		}
	}

	private string NewFileName()
	{
		var stamp = DateTime.UtcNow.ToString("yyyyMMdd'T'HHmmssfff", CultureInfo.InvariantCulture);
		return $"{Options.ApplicationName}-{stamp}-{Guid.NewGuid().ToString("N")[..8]}{ReportExt}";
	}

	private static string GetOSVersion()
	{
		if (OperatingSystem.IsWindows())
			return GetWindowsVersion();
		return RuntimeInformation.OSDescription;
	}

	private const string RegPath = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion";

	[System.Runtime.Versioning.SupportedOSPlatform("windows")]
	private static string GetWindowsVersion()
	{
		using var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(RegPath);

		var v = Environment.OSVersion.Version;
		int ubr = key?.GetValue("UBR") as int? ?? 0;

		string name = GetProductName(key, v.Build);

		string? release = key?.GetValue("DisplayVersion") as string
					   ?? key?.GetValue("ReleaseId") as string;

		string version = $"{v.Major}.{v.Minor}.{v.Build}.{ubr}";

		return string.IsNullOrEmpty(release)
			? $"{name} [{version}]"
			: $"{name} {release} [{version}]";
	}

	[System.Runtime.Versioning.SupportedOSPlatform("windows")]
	private static string GetProductName(Microsoft.Win32.RegistryKey? key, int build)
	{
		var installationType = key?.GetValue("InstallationType") as string;
		bool isClient = installationType is null ||
						installationType.Equals("Client", StringComparison.OrdinalIgnoreCase);

		if (!isClient)
		{
			var product = key?.GetValue("ProductName") as string;
			return product is null ? "Microsoft Windows Server" : $"Microsoft {product}";
		}

		return build >= 22000 ? "Microsoft Windows 11" : "Microsoft Windows 10";
	}

	private static string VersionOf(Assembly assembly)
	{
		string? informationalVersion = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;

		if (string.IsNullOrEmpty(informationalVersion))
			return assembly.GetName().Version?.ToString() ?? "unknown";

		int separator = informationalVersion.IndexOf('+');
		if (separator < 0)
			return informationalVersion;
		else
			return informationalVersion[..separator];
	}

	private static string GetComponentVersion(object? obj)
	{
		if (obj is null)
			return "none";

		return Safe(() =>
		{
			Type type = obj.GetType();
			return $"{type.Name} ({type.Assembly.GetName().Name} {VersionOf(type.Assembly)})";
		});
	}
}
