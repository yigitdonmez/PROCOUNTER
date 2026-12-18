using Android.App;
using Android.Content.PM;
using Android.OS;
using Android.Views;
using AndroidX.Core.View;

namespace CalorieTracker.Mobile
{
    [Activity(Theme = "@style/Maui.SplashTheme", MainLauncher = true, ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation | ConfigChanges.UiMode | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.Density)]
    public class MainActivity : MauiAppCompatActivity
    {
        protected override void OnCreate(Bundle? savedInstanceState)
        {
            base.OnCreate(savedInstanceState);

            if (Window is { } window)
            {
                // Dark icons need Android 8 for both bars. Older versions keep dark bars with light icons.
                bool lightBars = OperatingSystem.IsAndroidVersionAtLeast(26);
                var color = Android.Graphics.Color.ParseColor(lightBars ? "#F3F7FD" : "#0F0F13");
                #pragma warning disable CA1422
                window.SetStatusBarColor(color);
                window.SetNavigationBarColor(color);
                #pragma warning restore CA1422

                if (WindowCompat.GetInsetsController(window, window.DecorView) is { } bars)
                {
                    bars.AppearanceLightStatusBars = lightBars;
                    bars.AppearanceLightNavigationBars = lightBars;
                }
            }
        }
    }
}