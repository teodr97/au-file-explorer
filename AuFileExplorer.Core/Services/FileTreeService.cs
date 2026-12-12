using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace AuFileExplorer.Core.Services
{
    public class FileTreeService
    {
        public FileTreeService() { }

        public List<DirectoryInfo> GetDirectories(string path)
        {
            var dir = new DirectoryInfo(path);

            return dir.GetDirectories().ToList();
        }

        public List<FileInfo> GetFiles(string path)
        {
            var dir = new DirectoryInfo(path);

            return dir.GetFiles().ToList();
        }

        public List<DirectoryInfo> GetDriveRoots()
        {
            return DriveInfo.GetDrives()
                            .Where(d => d.IsReady)
                            .Select(d => d.RootDirectory)
                            .ToList();
        }
    }
}
