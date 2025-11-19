using Lucene.Net.Analysis.Standard;
using Lucene.Net.Documents;
using Lucene.Net.Index;
using Lucene.Net.QueryParsers.Classic;
using Lucene.Net.Search;
using Lucene.Net.Store;
using NovaCraft.FullTextSearch.Models;
using System.Text.Json;

namespace NovaCraft.FullTextSearch
{
    public class SearchEngine
    {
        private readonly Dictionary<string, FSDirectory> indexes = new();
        private readonly Dictionary<string, SearchConfig> configs = new();
        private readonly string IndexPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Index");
        private string MetadataFile => Path.Combine(IndexPath, "config.json");

        private readonly Dictionary<string, int> indexedRowsCount = new();

        public SearchEngine()
        {
            if (!System.IO.Directory.Exists(IndexPath))
                System.IO.Directory.CreateDirectory(IndexPath);

            LoadMetadata();
        }

        public void AddSearchConfig(SearchConfig config)
        {
            if (!configs.ContainsKey(config.Name))
            {
                configs[config.Name] = config;
                var dirPath = Path.Combine(IndexPath, config.Name);
                if (!System.IO.Directory.Exists(dirPath))
                    System.IO.Directory.CreateDirectory(dirPath);

                indexes[config.Name] = FSDirectory.Open(dirPath);
                indexedRowsCount[config.Name] = 0;
            }
        }

        public void IndexData(string tableName, Dictionary<string, object> rowData)
        {
            foreach (var config in configs.Values)
            {
                var columnsToIndex = config.Columns.FindAll(c => c.Table == tableName);
                if (columnsToIndex.Count == 0) continue;

                using var analyzer = new StandardAnalyzer(Lucene.Net.Util.LuceneVersion.LUCENE_48);
                var writerConfig = new IndexWriterConfig(Lucene.Net.Util.LuceneVersion.LUCENE_48, analyzer);
                using var writer = new IndexWriter(indexes[config.Name], writerConfig);

                var doc = new Document();
                foreach (var col in columnsToIndex)
                {
                    if (rowData.ContainsKey(col.Column))
                        doc.Add(new TextField(col.Column, rowData[col.Column]?.ToString() ?? "", Field.Store.YES));
                }

                writer.AddDocument(doc);
                writer.Flush(triggerMerge: false, applyAllDeletes: false);
                indexedRowsCount[config.Name]++;
            }
        }

        public int GetIndexedCount(string searchName)
        {
            return indexedRowsCount.ContainsKey(searchName) ? indexedRowsCount[searchName] : 0;
        }

        public List<Dictionary<string, string>> Find(string searchName, string input)
        {
            var results = new List<Dictionary<string, string>>();
            if (!configs.ContainsKey(searchName)) return results;

            using var analyzer = new StandardAnalyzer(Lucene.Net.Util.LuceneVersion.LUCENE_48);
            using var reader = DirectoryReader.Open(indexes[searchName]);
            var searcher = new IndexSearcher(reader);

            var parser = new MultiFieldQueryParser(
                Lucene.Net.Util.LuceneVersion.LUCENE_48,
                configs[searchName].Columns.ConvertAll(c => c.Column).ToArray(),
                analyzer
            )
            {
                AllowLeadingWildcard = true
            };

            Query query;
            try
            {
                var modifiedInput = string.Join(" ", input.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(t => $"*{t}*"));
                query = parser.Parse(modifiedInput);
            }
            catch (ParseException)
            {
                return results;
            }

            var hits = searcher.Search(query, int.MaxValue);

            foreach (var hit in hits.ScoreDocs)
            {
                var doc = searcher.Doc(hit.Doc);
                var row = new Dictionary<string, string>();
                foreach (var col in configs[searchName].Columns)
                {
                    row[col.Column] = doc.Get(col.Column);
                }
                results.Add(row);
            }

            return results;
        }

        private void SaveMetadata()
        {
            try
            {
                var json = JsonSerializer.Serialize(configs);
                System.IO.File.WriteAllText(MetadataFile, json);
            }
            catch { }
        }

        private void LoadMetadata()
        {
            if (System.IO.File.Exists(MetadataFile))
            {
                try
                {
                    var json = System.IO.File.ReadAllText(MetadataFile);
                    var loadedConfigs = JsonSerializer.Deserialize<Dictionary<string, SearchConfig>>(json);
                    if (loadedConfigs != null)
                    {
                        foreach (var kvp in loadedConfigs)
                        {
                            AddSearchConfig(kvp.Value);
                        }
                    }
                }
                catch { }
            }
        }
    }
}
