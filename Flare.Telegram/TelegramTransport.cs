using Flare.Core;
using System.Text;
using Telegram.Bot;
using Telegram.Bot.Exceptions;
using Telegram.Bot.Types;

namespace Flare.Telegram;

public sealed class TelegramTransport : IReportTransport, IDisposable
{
	private const int CaptionMaxLength = 1024;
	private const int MessageMaxLength = 4096;

	private readonly TelegramTransportOptions _options;
	private readonly HttpClient _httpClient;
	private readonly TelegramBotClient _client;
	private readonly ChatId _chatId;

	public TelegramTransport(string token, long chatId)
		: this(new TelegramTransportOptions { Token = token, ChatId = chatId })
	{
	}

	public TelegramTransport(TelegramTransportOptions options)
	{
		ArgumentNullException.ThrowIfNull(options);
		ArgumentException.ThrowIfNullOrWhiteSpace(options.Token);
		ArgumentOutOfRangeException.ThrowIfLessThan(options.MaxAttempts, 1);

		_options = options;
		_httpClient = new HttpClient { Timeout = options.Timeout };
		_client = new TelegramBotClient(options.Token, _httpClient);
		_chatId = new ChatId(options.ChatId);
	}

	public void Dispose()
	{
		_httpClient.Dispose();
	}

	public bool IsRejected { get; private set; } = false;

	public async Task SendAsync(CrashReport report, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(report);

		if (IsRejected)
			throw new InvalidOperationException("Telegram rejected this bot token or chat. Fix the configuration and restart.");

		var caption = report.Summary.Length > 0
			? Truncate(report.Summary, CaptionMaxLength)
			: null;

		await ExecuteAsync(ct =>
		{
			var stream = new MemoryStream(Encoding.UTF8.GetBytes(report.ToString()), writable: false);
			return _client.SendDocument(
				chatId: _chatId,
				document: InputFile.FromStream(stream, report.FileName),
				caption: caption,
				messageThreadId: _options.MessageThreadId,
				cancellationToken: ct);
		},
		cancellationToken).ConfigureAwait(false);
	}

	private async Task ExecuteAsync(Func<CancellationToken, Task> action, CancellationToken cancellationToken)
	{
		for (var attempt = 1; true; attempt++)
		{
			try
			{
				await action(cancellationToken).ConfigureAwait(false);
				return;
			}
			catch (ApiRequestException e) when (e.ErrorCode is 401 or 403 or 404)
			{
				IsRejected = true;
				throw;
			}
			catch (ApiRequestException e) when (e.ErrorCode == 429 && attempt < _options.MaxAttempts)
			{
				var delay = TimeSpan.FromSeconds(e.Parameters?.RetryAfter ?? 5);

				if (delay > _options.MaxRetryDelay)
					throw;

				await Task.Delay(delay, cancellationToken).ConfigureAwait(false);
			}
			catch (Exception e) when (IsTransient(e) && attempt < _options.MaxAttempts)
			{
				await Task.Delay(TimeSpan.FromSeconds(attempt * 2), cancellationToken).ConfigureAwait(false);
			}
		}
	}

	private static string Truncate(string value, int maxLength)
	{
		if (value.Length <= maxLength)
			return value;

		var cut = maxLength - 3;

		if (char.IsHighSurrogate(value[cut - 1]))
			cut--;

		return string.Concat(value.AsSpan(0, cut - 4), "...");
	}

	private static bool IsTransient(Exception exception) => exception switch
	{
		OperationCanceledException => false,
		ApiRequestException api => api.ErrorCode >= 500,
		RequestException => true,
		HttpRequestException => true,
		IOException => true,
		_ => false,
	};
}
