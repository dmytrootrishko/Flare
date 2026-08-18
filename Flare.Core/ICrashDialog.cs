namespace Flare.Core;

public readonly record struct UserDecision(bool IsSend, string? Comment)
{
	public static UserDecision Send(string? comment = null) => new(true, comment);
	public static UserDecision Discard => new(false, null);
}

public interface ICrashDialog
{
	Task<UserDecision> AskAsync(CrashReport report, CancellationToken cancellationToken);
}