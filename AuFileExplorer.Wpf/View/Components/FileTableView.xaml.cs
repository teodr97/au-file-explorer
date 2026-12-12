using AuFileExplorer.Core.Services;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Navigation;
using System.Windows.Shapes;
using System.Xml.Linq;
using Path = System.IO.Path;

namespace AuFileExplorer.Wpf.View.Components
{
    /// <summary>
    /// Interaction logic for FileTableView.xaml
    /// </summary>
    public partial class FileTableView : UserControl
    {
        private readonly FileTreeService _fileTreeService;

        public FileTableView(FileTreeService fileTreeService)
        {
            InitializeComponent();
            _fileTreeService = fileTreeService;
        }

        public void DisplayFolderContents(string path)
        {
            DirectoryInfo directory = new DirectoryInfo(path);
            
            // Clear the previous view.
            listView.Items.Clear();

            try
            {
                foreach (DirectoryInfo sub in _fileTreeService.GetDirectories(path))
                    listView.Items.Add(new TreeViewItem
                    {
                        Tag = sub,
                        Header = BuildHeader(GetFileIcon(sub.FullName), sub.Name)
                    });

                foreach (FileInfo file in _fileTreeService.GetFiles(path))
                    listView.Items.Add(new TreeViewItem
                    {
                        Tag = file,
                        Header = BuildHeader(GetFileIcon(file.FullName), file.Name)
                    });
            }
            catch (UnauthorizedAccessException)
            {
                // Protected folder.
                // TODO implement exception handling.
            }
            catch (IOException)
            {
                // Drive not ready, file corrupted or already in use, etc.
                // TODO implement exception handling.
            }
        }

        private ImageSource? GetFileIcon(string path)
        {
            string ext = System.IO.Path.GetExtension(path);

            var icon = ShellIcon.GetIcon(path, isDirectory: false);

            return icon;
        }

        private static object BuildHeader(ImageSource? icon, string text)
        {
            var panel = new StackPanel { Orientation = Orientation.Horizontal };

            if (icon != null)
                panel.Children.Add(new Image
                {
                    Source = icon,
                    Width = 16,
                    Height = 16,
                    Margin = new Thickness(0, 0, 4, 0)
                });

            panel.Children.Add(new TextBlock
            {
                Text = text,
                VerticalAlignment = VerticalAlignment.Center
            });

            return panel;
        }
    }
}
