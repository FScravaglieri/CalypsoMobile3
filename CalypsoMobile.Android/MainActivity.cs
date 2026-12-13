using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using Android.Views;
using AndroidX.Core.Content;
using Avalonia;
using Avalonia.Android;
using CalypsoMobile.ViewModels;
using System.IO;
using System.Threading.Tasks;

namespace CalypsoMobile.Android;

[Activity(
    Label = "Calypso Mobile",
    Theme = "@style/Theme.AppCompat.NoActionBar",
    Icon = "@drawable/icon",
    MainLauncher = true,
Exported = true,
    WindowSoftInputMode = SoftInput.AdjustResize, // <--- ADAUGĂ ACEASTĂ LINIE
    ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.UiMode)]
public class MainActivity : AvaloniaMainActivity<App>
{
    protected override AppBuilder CustomizeAppBuilder(AppBuilder builder)
    {
        return base.CustomizeAppBuilder(builder)
            .WithInterFont();
    }

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);

        // Conectăm deschiderea nativă Android la ViewModel-ul aplicației
        MainViewModel.DeschidePdfPlatformaAsync = (filePath) =>
        {
            var javaFile = new Java.IO.File(filePath);
            var uri = FileProvider.GetUriForFile(
                this,
                PackageName + ".fileprovider",
                javaFile);

            var intent = new Intent(Intent.ActionView);
            intent.SetDataAndType(uri, "application/pdf");
            intent.AddFlags(ActivityFlags.GrantReadUriPermission);
            intent.AddFlags(ActivityFlags.NewTask);

            StartActivity(intent);
            return Task.CompletedTask;
        };
    }
}
