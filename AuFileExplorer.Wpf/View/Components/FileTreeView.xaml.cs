using AuFileExplorer.Core.Services;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection.PortableExecutable;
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

namespace AuFileExplorer.Wpf.View.Components
{
    /// <summary>
    /// Interaction logic for UserControl1.xaml
    /// </summary>
    public partial class FileTreeView : UserControl
    {
        private const string Placeholder = "__placeholder__";
        private readonly FileTreeService _fileTreeService;
        private readonly FileTableView _fileTableView;
        private readonly Dictionary<string, ImageSource?> _fileIconCache = new(StringComparer.OrdinalIgnoreCase);

        public FileTreeView(FileTreeService fileTreeService, FileTableView fileTableView)
        {
            _fileTreeService = fileTreeService;
            _fileTableView = fileTableView;
            InitializeComponent();

            // One handler catches Expanded from every TreeViewItem (it bubbles).
            fileTreeView.AddHandler(TreeViewItem.ExpandedEvent,
                new RoutedEventHandler(OnItemExpanded));

            foreach (DirectoryInfo root in _fileTreeService.GetDriveRoots())
                fileTreeView.Items.Add(CreateDirectoryNode(root));
        }

        private TreeViewItem CreateDirectoryNode(DirectoryInfo dir)
        {
            var node = new TreeViewItem { Tag = dir };
            node.Header = BuildHeader(ShellIcon.GetIcon(dir.FullName, isDirectory: true), dir.Name);
            // Render this folder's contents in the file table view when its node is clicked.
            node.AddHandler(TreeViewItem.MouseLeftButtonUpEvent,
                new RoutedEventHandler((s, e) =>
                {
                    _fileTableView.DisplayFolderContents(dir.FullName);
                    e.Handled = true;
                }));
            // Make the expander arrow show for each drive node.
            node.Items.Add(Placeholder);   
            return node;
        }

        private void OnItemExpanded(object sender, RoutedEventArgs e)
        {
            var node = (TreeViewItem)e.OriginalSource;

            // Already loaded? Do nothing.
            if (node.Items.Count != 1 || !Equals(node.Items[0], Placeholder))
                return;

            node.Items.Clear();

            if (node.Tag is not DirectoryInfo dir)
                return;

            try
            {
                foreach (DirectoryInfo sub in _fileTreeService.GetDirectories(dir.FullName))
                    node.Items.Add(CreateDirectoryNode(sub));

                foreach (FileInfo file in _fileTreeService.GetFiles(dir.FullName))
                    node.Items.Add(new TreeViewItem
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

            if (!_fileIconCache.TryGetValue(ext, out ImageSource? icon))
            {
                icon = ShellIcon.GetIcon(path, isDirectory: false);
                _fileIconCache[ext] = icon;
            }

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
