using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace Flare.Wpf;

internal static class FlareTheme
{
	private const string PackRoot = "pack://application:,,,/Flare.Wpf;component/Themes/";

	public static void Apply(Window window, WpfDialogOptions options)
	{
		ArgumentNullException.ThrowIfNull(window);
		ArgumentNullException.ThrowIfNull(options);

		ResourceDictionary dictionary = [];

		if (options.IsolateFromAppStyles)
			dictionary.MergedDictionaries.Add(Load("Isolation.xaml"));

		dictionary.MergedDictionaries.Add(Load(options.Theme == FlareThemeMode.Light ? "Light.xaml" : "Dark.xaml"));
		dictionary.MergedDictionaries.Add(Load("Controls.xaml"));

		window.Resources.MergedDictionaries.Add(dictionary);

		ApplyTitleBar(window, options.Theme == FlareThemeMode.Dark);
	}

	private static ResourceDictionary Load(string fileName)
	{
		return new ResourceDictionary()
		{
			Source = new Uri(PackRoot + fileName, UriKind.Absolute)
		};
	}

	private static void ApplyTitleBar(Window window, bool isDark)
	{
		var handle = new WindowInteropHelper(window).Handle;

		if (handle != IntPtr.Zero)
		{
			SetImmersiveDarkMode(handle, isDark);
			return;
		}

		window.SourceInitialized += OnSourceInitialized;

		void OnSourceInitialized(object? s, EventArgs e)
		{
			window.SourceInitialized -= OnSourceInitialized;
			var handle2 = new WindowInteropHelper(window).Handle;
			SetImmersiveDarkMode(handle2, isDark);
		}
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
