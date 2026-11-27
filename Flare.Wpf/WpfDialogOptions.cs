namespace Flare.Wpf;

public enum FlareThemeMode
{
	Light,
	Dark,
}

public sealed class WpfDialogOptions
{
	public FlareThemeMode Theme { get; set; } = FlareThemeMode.Light;
	public bool IsolateFromAppStyles { get; set; } = true;
	public bool UseApplicationResources { get; set; }
}
