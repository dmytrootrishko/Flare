using System.Reflection;

namespace Flare.Core;

public sealed class CrashReporterOptions
{
	private string? _applicationName;
	private string? _reportDirectory;

	public IReportTransport? Transport { get; set; }

	public ICrashDialog? Dialog { get; set; }

	public string ApplicationName
	{
		get => _applicationName ??= DefaultApplicationName();
		set => _applicationName = string.IsNullOrWhiteSpace(value) ? null : value;
	}

	public string ReportDirectory
	{
		get => _reportDirectory ??= "";
		set => _reportDirectory = string.IsNullOrWhiteSpace(value) ? null : value;
	}

	public int MaxStoredReports { get; set; } = 24;
	public int MaxBreadcrumbs { get; set; } = 24;
	public bool IsWriteTimestampToBreadcrumbs { get; set; } = true;
	public bool IncludeMachineName { get; set; } = true;
	public bool IncludeUserName { get; set; } = true;
	public bool IncludeCultureInfo { get; set; } = true;
	public bool IncludeFlareVersion { get; set; } = true;
	public IDictionary<string, string> Context { get; } = new Dictionary<string, string>();
	public Action<string, Exception?>? OnInnerError { get; set; } = null;

	internal void Validate()
	{
		ArgumentOutOfRangeException.ThrowIfLessThan(MaxStoredReports, 1);
		ArgumentOutOfRangeException.ThrowIfNegative(MaxBreadcrumbs);
		ArgumentException.ThrowIfNullOrWhiteSpace(ReportDirectory);
	}

	public static string DefaultApplicationName()
	{
		try
		{
			return Assembly.GetEntryAssembly()?.GetName().Name
				?? Path.GetFileNameWithoutExtension(Environment.ProcessPath)
				?? "Application";
		}
		catch
		{
			return "Application";
		}
	}
}