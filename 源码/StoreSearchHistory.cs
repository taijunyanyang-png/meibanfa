using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;

namespace RestaurantReviews
{
    internal sealed class StoreSearchHistory
    {
        private const int Limit = 20;
        private readonly string path;
        private readonly List<Entry> entries;

        public sealed class Entry
        {
            public string Keyword { get; set; }
            public bool Online { get; set; }
        }

        public StoreSearchHistory() : this(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "RestaurantReviewAssistant", "store-search-history.json")) { }

        internal StoreSearchHistory(string path)
        {
            this.path = path;
            entries = Read();
        }

        public IEnumerable<Entry> Entries { get { return entries; } }

        public void Record(string keyword, bool online)
        {
            keyword = keyword.Trim();
            if (keyword.Length == 0) return;
            entries.RemoveAll(entry => entry.Online == online && string.Equals(entry.Keyword, keyword, StringComparison.OrdinalIgnoreCase));
            entries.Insert(0, new Entry { Keyword = keyword, Online = online });
            if (entries.Count > Limit) entries.RemoveAt(Limit);
            Save();
        }

        public void Clear()
        {
            entries.Clear();
            Save();
        }

        private List<Entry> Read()
        {
            try
            {
                if (File.Exists(path))
                {
                    var saved = new JavaScriptSerializer().Deserialize<List<Entry>>(File.ReadAllText(path, Encoding.UTF8));
                    if (saved != null) return saved.Where(entry => entry != null && !string.IsNullOrWhiteSpace(entry.Keyword) && entry.Keyword.Length <= 96).Take(Limit).ToList();
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            catch (ArgumentException) { }
            catch (InvalidOperationException) { }
            return new List<Entry>();
        }

        private void Save()
        {
            string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllText(temporary, new JavaScriptSerializer().Serialize(entries), new UTF8Encoding(false));
                try
                {
                    if (File.Exists(path)) File.Replace(temporary, path, null);
                    else File.Move(temporary, path);
                }
                finally { File.Delete(temporary); }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
}
