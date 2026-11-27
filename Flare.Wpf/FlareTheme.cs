using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace Flare.Wpf;

internal static class FlareTheme
{
	private const string PackRoot = "pack://application:,,,/Flare.Wpf;component/Themes/";

	private const string PaletteKey = "Flare.Brush.Background";
	private const string StylesKey = "Flare.WindowStyle";

	private const string IsDarkKey = "Flare.IsDark";

	public static void Apply(Window window, WpfDialogOptions options)
	{
		ArgumentNullException.ThrowIfNull(window);
		ArgumentNullException.ThrowIfNull(options);

		bool loadPalette = !options.UseApplicationResources || window.TryFindResource(PaletteKey) is null;
		bool loadStyles = !options.UseApplicationResources || window.TryFindResource(StylesKey) is null;

		ResourceDictionary dictionary = [];

		if (options.IsolateFromAppStyles)
			dictionary.MergedDictionaries.Add(Load("Isolation.xaml"));

		if (loadPalette)
			dictionary.MergedDictionaries.Add(Load(options.Theme == FlareThemeMode.Light ? "Light.xaml" : "Dark.xaml"));

		if (loadStyles)
			dictionary.MergedDictionaries.Add(Load("Controls.xaml"));

		window.Resources.MergedDictionaries.Add(dictionary);

		window.SetResourceReference(IsDarkTitleBarProperty, IsDarkKey);
		window.SourceInitialized += OnSourceInitialized;
	}

	private static ResourceDictionary Load(string fileName)
	{
		return new ResourceDictionary()
		{
			Source = new Uri(PackRoot + fileName, UriKind.Absolute)
		};
	}

	private static readonly DependencyProperty IsDarkTitleBarProperty =
		DependencyProperty.RegisterAttached(
			"IsDarkTitleBar", typeof(bool), typeof(FlareTheme),
			new PropertyMetadata(false, (d, _) => ApplyTitleBar((Window)d)));

	private static void OnSourceInitialized(object? sender, EventArgs e)
	{
		var window = (Window)sender!;
		window.SourceInitialized -= OnSourceInitialized;
		ApplyTitleBar(window);
	}

	private static void ApplyTitleBar(Window window)
	{
		var handle = new WindowInteropHelper(window).Handle;
		SetImmersiveDarkMode(handle, (bool)window.GetValue(IsDarkTitleBarProperty));
	}

	private const int DwmwaUseImmersiveDarkMode = 20;
	private const int DwmwaUseImmersiveDarkModeBefore20H1 = 19;

	private static void SetImmersiveDarkMode(nint handle, bool isDark)
	{
		if (handle == IntPtr.Zero)
			return;

		int value = isDark ? 1 : 0;

		try
		{
			if (DwmSetWindowAttribute(handle, DwmwaUseImmersiveDarkMode, ref value, sizeof(int)) != 0)
				_ = DwmSetWindowAttribute(handle, DwmwaUseImmersiveDarkModeBefore20H1, ref value, sizeof(int));
		}
		catch (DllNotFoundException)
		{
		}
		catch (EntryPointNotFoundException)
		{
		}
	}

	[DllImport("dwmapi.dll", SetLastError = true)]
	private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
}
