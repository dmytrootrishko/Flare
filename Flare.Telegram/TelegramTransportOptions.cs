namespace Flare.Telegram;

public sealed class TelegramTransportOptions
{
	public required string Token { get; set; }
	public required long ChatId { get; set; }
	public int? MessageThreadId { get; set; }
	public TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(30);
	public TimeSpan MaxRetryDelay { get; set; } = TimeSpan.FromSeconds(60);
	public int MaxAttempts { get; set; } = 3;
}
