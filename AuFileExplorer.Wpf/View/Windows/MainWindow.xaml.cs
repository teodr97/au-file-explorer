using System.Windows;
using System.Windows.Controls;
using AuFileExplorer.Wpf.View.Components;

namespace AuFileExplorer.Wpf
{
    /// <summary>
    /// Interaction logic for MainWindow.xaml
    /// </summary>
    public partial class MainWindow : Window
    {
        public MainWindow(FileTreeView fileTreeView, FileTableView fileTableView)
        {
            InitializeComponent();
            fileTreeHost.Content = fileTreeView;
            fileTableHost.Content = fileTableView;
        }
    }
}