namespace Flare.Core;

public interface IReportTransport
{
	Task SendAsync(CrashReport report, CancellationToken cancellationToken);
}