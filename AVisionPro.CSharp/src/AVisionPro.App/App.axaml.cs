using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using AVisionPro.App.ViewModels;
using AVisionPro.App.Views;

namespace AVisionPro.App;

public partial class App : Application
{
    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            AppServices.Instance.Initialize();
            desktop.MainWindow = new MainWindow
            {
                DataContext = new MainWindowViewModel(AppServices.Instance),
            };
        }

        base.OnFrameworkInitializationCompleted();
    }
}