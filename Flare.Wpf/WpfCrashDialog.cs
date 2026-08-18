
using Flare.Core;
using System.Windows;
using System.Windows.Threading;

namespace Flare.Wpf;

public sealed class WpfCrashDialog : ICrashDialog
{
	public Task<UserDecision> AskAsync(CrashReport report, CancellationToken cancellationToken)
	{
		var dispatcher = Application.Current?.Dispatcher ?? Dispatcher.CurrentDispatcher;

		if (dispatcher.HasShutdownStarted || dispatcher.HasShutdownFinished)
			return Task.FromResult(UserDecision.Send());

		return dispatcher.InvokeAsync(() => Ask(report), DispatcherPriority.Send, cancellationToken).Task;
	}

	private static UserDecision Ask(CrashReport report)
	{
		var window = new CrashReportDialog(report) { Owner = FindOwner() };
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
