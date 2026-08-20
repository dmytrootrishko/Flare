using Flare.Core;
using System.Windows;
using System.Windows.Input;

namespace Flare.Wpf;

/// <summary>
/// Interaction logic for CrashReportDialog.xaml
/// </summary>
public partial class CrashReportDialog : Window
{
	private readonly CrashReport _report;
	private string _comment = "";
	private bool _showingReport = false;

	public CrashReportDialog(CrashReport report) : this(report, new()) { }

	public CrashReportDialog(CrashReport report, WpfDialogOptions options)
	{
		ArgumentNullException.ThrowIfNull(report);
		ArgumentNullException.ThrowIfNull(options);
		InitializeComponent();
		_report = report;
		FlareTheme.Apply(this, options);
		Loaded += (_, _) => TextArea.Focus();
	}

	public UserDecision Decision { get; private set; } = UserDecision.Discard;

	private void SendButton_Click(object sender, RoutedEventArgs e)
	{
		Decision = UserDecision.Send(CurrentComment);
		Close();
	}

	private void DeclineButton_Click(object sender, RoutedEventArgs e)
	{
		Decision = UserDecision.Discard;
		Close();
	}

	private void ShowReportButton_Click(object sender, RoutedEventArgs e) => ShowReport(true);

	private void BackButton_Click(object sender, RoutedEventArgs e) => ShowReport(false);

	private void Window_KeyDown(object sender, KeyEventArgs e)
	{
		if (e.Key != Key.Escape)
			return;

		if (_showingReport)
			ShowReport(false);
		else
			Close();
	}

	private string CurrentComment => _showingReport ? _comment : TextArea.Text;

	private void ShowReport(bool show)
	{
		if (show)
		{
			_comment = TextArea.Text;
			TextArea.Text = _report.WithUserComment(_comment).ToString();
		}
		else
		{
			TextArea.Text = _comment;
		}

		_showingReport = show;
		TextArea.IsReadOnly = show;
		TextArea.TextWrapping = show ? TextWrapping.NoWrap : TextWrapping.Wrap;

		var editing = show ? Visibility.Collapsed : Visibility.Visible;
		HeaderTextBlock.Visibility = editing;
		PromptTextBlock.Visibility = editing;
		ShowReportButton.Visibility = editing;
		BackButton.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
	}
}
