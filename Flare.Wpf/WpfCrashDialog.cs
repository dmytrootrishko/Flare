
using Flare.Core;
using System.Windows;
using System.Windows.Threading;

namespace Flare.Wpf;

public sealed class WpfCrashDialog : ICrashDialog
{
	public WpfCrashDialog() : this(new()) { }

	public WpfCrashDialog(WpfDialogOptions options)
	{
		ArgumentNullException.ThrowIfNull(options);
		Options = options;
	}

	public WpfDialogOptions Options { get; init; }

	public Task<UserDecision> AskAsync(CrashReport report, CancellationToken cancellationToken)
	{
		var dispatcher = Application.Current?.Dispatcher ?? Dispatcher.CurrentDispatcher;

		if (dispatcher.HasShutdownStarted || dispatcher.HasShutdownFinished)
			return Task.FromResult(UserDecision.Send());

		return dispatcher.InvokeAsync(() => Ask(report), DispatcherPriority.Send, cancellationToken).Task;
	}

	private UserDecision Ask(CrashReport report)
	{
		var window = new CrashReportDialog(report, Options) { Owner = FindOwner() };
		window.ShowDialog();
		return window.Decision;
	}

	private static Window? FindOwner()
	{
		var windows = Application.Current?.Windows;

		if (windows is null)
			return null;

		return windows.OfType<Window>().FirstOrDefault(w => w.IsActive && w.IsLoaded)
			?? windows.OfType<Window>().FirstOrDefault(w => w.IsLoaded && w.IsVisible);
	}
}
