using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.VisualTree;
using CalypsoMobile.ViewModels;
using System.Threading.Tasks;

namespace CalypsoMobile.Views;

public partial class MainView : UserControl
{
    private const double WideScreenThreshold = 950;

    public MainView()
    {
        InitializeComponent();

        AddHandler(GotFocusEvent, OnControlGotFocus, RoutingStrategies.Tunnel | RoutingStrategies.Bubble);
        AddHandler(LostFocusEvent, OnControlLostFocus, RoutingStrategies.Tunnel | RoutingStrategies.Bubble);
        AddHandler(PointerPressedEvent, OnControlPointerPressed, RoutingStrategies.Tunnel | RoutingStrategies.Bubble);

        this.SizeChanged += (_, e) => UpdateWideScreenMode(e.NewSize.Width);
    }

    private void UpdateWideScreenMode(double width)
    {
        if (DataContext is MainViewModel vm && width > 0)
        {
            vm.IsWideScreen = width >= WideScreenThreshold;
        }
    }

    private async void OnControlPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        var textBox = (e.Source as Control)?.FindAncestorOfType<TextBox>(includeSelf: true);
        if (textBox != null)
        {
            await RidicaEcranPentruTastaturaAsync(textBox);
        }
    }

    private async void OnControlGotFocus(object? sender, FocusChangedEventArgs e)
    {
        var textBox = (e.Source as Control)?.FindAncestorOfType<TextBox>(includeSelf: true);
        if (textBox != null)
        {
            await RidicaEcranPentruTastaturaAsync(textBox);
        }
    }

    private async Task RidicaEcranPentruTastaturaAsync(TextBox textBox)
    {
        if (DataContext is not MainViewModel vm) return;

        // Pe ecran mare nu ascundem navigarea pentru tastatură virtuală
        if (vm.IsWideScreen) return;

        vm.IsKeyboardOpen = true;

        await Task.Delay(350);

        if (vm.CurrentScreen == "Activity" && ActivityScrollViewer != null)
        {
            ActivityScrollViewer.ScrollToEnd();
        }
        else
        {
            var cardParinte = textBox.FindAncestorOfType<Border>();
            if (cardParinte != null)
                cardParinte.BringIntoView();
            else
                textBox.BringIntoView();
        }
    }

    private void OnControlLostFocus(object? sender, RoutedEventArgs e)
    {
        var textBox = (e.Source as Control)?.FindAncestorOfType<TextBox>(includeSelf: true);
        if (textBox != null && DataContext is MainViewModel vm)
        {
            vm.IsKeyboardOpen = false;
        }
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);

        UpdateWideScreenMode(Bounds.Width);

        if (DataContext is MainViewModel viewModel)
        {
            viewModel.DeschideFisierLocalAsync = async (filePath) =>
            {
#if ANDROID
                var context = Android.App.Application.Context;
                var javaFile = new Java.IO.File(filePath);
                var uri = AndroidX.Core.Content.FileProvider.GetUriForFile(
                    context,
                    context.PackageName + ".fileprovider",
                    javaFile);

                var intent = new Android.Content.Intent(Android.Content.Intent.ActionView);
                intent.SetDataAndType(uri, "application/pdf");
                intent.AddFlags(Android.Content.ActivityFlags.GrantReadUriPermission);
                intent.AddFlags(Android.Content.ActivityFlags.NewTask);

                context.StartActivity(intent);
#else
                var currentTopLevel = TopLevel.GetTopLevel(this);
                if (currentTopLevel?.StorageProvider != null && currentTopLevel.Launcher != null)
                {
                    var file = await currentTopLevel.StorageProvider.TryGetFileFromPathAsync(filePath);
                    if (file != null)
                    {
                        await currentTopLevel.Launcher.LaunchFileAsync(file);
                    }
                }
#endif
            };
        }
    }
}
