using Flare.Core;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Threading;

namespace Flare.Wpf;

public static class WpfCrashReporterExtensions
{
	private static readonly ConditionalWeakTable<Application, object> installed = [];

	public static CrashReporterOptions UseWpfDialog(this CrashReporterOptions options)
	{
		ArgumentNullException.ThrowIfNull(options);
		options.Dialog = new WpfCrashDialog();
		return options;
	}

	public static CrashReporterOptions UseWpfDialog(this CrashReporterOptions options, Action<WpfDialogOptions>? configure)
	{
		ArgumentNullException.ThrowIfNull(options);

		var dialogOptions = new WpfDialogOptions();
		configure?.Invoke(dialogOptions);
		options.Dialog = new WpfCrashDialog(dialogOptions);

		return options;
	}

	public static CrashReporter InitializeWpfHandlers(this CrashReporter reporter, Application? app = null, bool shutdownAfterReport = true)
	{
		ArgumentNullException.ThrowIfNull(reporter);

		if (app == null)
			app = Application.Current;

		if (app == null)
			throw new InvalidOperationException("No WPF Application instance is available.");

		if (installed.TryGetValue(app, out _))
			return reporter;

		installed.Add(app, new());

		app.DispatcherUnhandledException += (s, e) =>
		{
			e.Handled = true;
			Report(reporter, e.Exception);

			if (shutdownAfterReport)
				app.Shutdown(1);
		};

		return reporter;
	}

	private static void Report(CrashReporter reporter, Exception exception)
	{
		var frame = new DispatcherFrame();
		_ = RunAsync();
		Dispatcher.PushFrame(frame);

		async Task RunAsync()
		{
			try
			{
				if (await reporter.CaptureInteractiveAsync(exception).ConfigureAwait(true))
					await reporter.FlushAsync().ConfigureAwait(true);
			}
			finally
			{
				frame.Continue = false;
			}
		}
	}
}
