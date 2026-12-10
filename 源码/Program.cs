using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Forms;

namespace RestaurantReviews
{
    internal static class Program
    {
        [STAThread]
        private static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new NearbyWindow());
        }
    }

    internal static class MapSettings
    {
        private static readonly string DirectoryPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "RestaurantReviewAssistant");
        private const string MapFile = "baidu-map-ak.bin";
        private const string QianfanFile = "baidu-key.bin";

        public static string Read(bool qianfan = false)
        {
            string keyPath = Path.Combine(DirectoryPath, qianfan ? QianfanFile : MapFile);
            try
            {
                if (!File.Exists(keyPath)) return "";
                return Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(keyPath), null, DataProtectionScope.CurrentUser));
            }
            catch (Exception) { return ""; }
        }

        public static void Save(string value, bool qianfan = false)
        {
            string keyPath = Path.Combine(DirectoryPath, qianfan ? QianfanFile : MapFile);
            if (value.Length == 0)
            {
                File.Delete(keyPath);
                return;
            }
            Directory.CreateDirectory(DirectoryPath);
            byte[] bytes = ProtectedData.Protect(Encoding.UTF8.GetBytes(value), null, DataProtectionScope.CurrentUser);
            string temporary = keyPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
            File.WriteAllBytes(temporary, bytes);
            try
            {
                if (File.Exists(keyPath)) File.Replace(temporary, keyPath, null);
                else File.Move(temporary, keyPath);
            }
            finally { File.Delete(temporary); }
        }
    }
}
