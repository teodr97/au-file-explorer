using System.Windows;
using AuFileExplorer.Core.Services;
using AuFileExplorer.Wpf.View.Components;
using Microsoft.Extensions.DependencyInjection;

namespace AuFileExplorer.Wpf
{
    /// <summary>
    /// Interaction logic for App.xaml
    /// </summary>
    public partial class App : Application
    {
        public IServiceProvider Services { get; }

        public App()
        {
            Services = ConfigureServices();
        }

        private static IServiceProvider ConfigureServices()
        {
            var services = new ServiceCollection();

            services.AddSingleton<FileTreeService>();
            services.AddTransient<FileTreeView>();
            services.AddSingleton<FileTableView>();
            services.AddSingleton<MainWindow>();

            return services.BuildServiceProvider();
        }

        private void Application_Startup(object sender, StartupEventArgs e)
        {
            var wnd = Services.GetRequiredService<MainWindow>();

            wnd.Title = "Au File Explorer";
            wnd.Show();
        }
    }
}
