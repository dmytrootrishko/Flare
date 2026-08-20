namespace Flare.Core;

public class CrashReport
{
	internal const string DetailsSplitter = "---------- Details ----------";
	internal const string UserCommentSplitter = "---------- User comment ----------";

	public CrashReport(string summary, string details, string fileName)
	{
		Summary = summary;
		Details = details;
		FileName = fileName;
	}

	public string Summary { get; }
	public string Details { get; }
	public string FileName { get; }

	public CrashReport WithUserComment(string? comment)
	{
		if (string.IsNullOrWhiteSpace(comment))
			return this;
		else
		{
			string newSummary = $"{Summary}\n\n{UserCommentSplitter}\n{comment.Trim()}";
			return new CrashReport(newSummary, Details, FileName);
		}
	}

	public static CrashReport Parse(string text, string fileName)
	{
		text ??= string.Empty;
		var index = text.IndexOf(DetailsSplitter, StringComparison.Ordinal);

		return index < 0
			? new CrashReport("", text, fileName)
			: new CrashReport(text[..index].TrimEnd(), text[(index + DetailsSplitter.Length)..].TrimStart('\r', '\n'), fileName);
	}

	public override string ToString()
	{
		return $"{Summary}\n\n{DetailsSplitter}\n{Details}";
	}
}