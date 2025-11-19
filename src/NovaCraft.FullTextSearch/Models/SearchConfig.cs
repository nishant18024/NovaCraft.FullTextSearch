namespace NovaCraft.FullTextSearch.Models
{
    public class SearchConfig
    {
        public string Name { get; set; }
        public List<ColumnMapping> Columns { get; set; } = new List<ColumnMapping>();
    }
}
