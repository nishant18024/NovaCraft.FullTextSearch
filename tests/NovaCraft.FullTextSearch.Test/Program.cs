using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using NovaCraft.FullTextSearch;
using NovaCraft.FullTextSearch.Models;
using System.Diagnostics;

class Program
{
    static async Task Main()
    {
        var configuration = new ConfigurationBuilder()
           .SetBasePath(AppContext.BaseDirectory)
           .AddJsonFile("appsettings.json", optional: false, reloadOnChange: true)
           .Build();

        var engine = new SearchEngine();

        engine.AddSearchConfig(new SearchConfig
        {
            Name = "Products",
            Columns = new List<ColumnMapping>
            {
                new ColumnMapping { Table = "highValueProductsNew", Column = "Name" },
                new ColumnMapping { Table = "highValueProductsNew", Column = "Value" },
                new ColumnMapping { Table = "highValueProductsNew", Column = "Skid" }
            }
        });

        var connString = configuration.GetConnectionString("DefaultConnection");

        using var conn = new SqlConnection(connString);
        await conn.OpenAsync();

        var cmd = new SqlCommand("SELECT * FROM highValueProductsNew", conn);

        int totalRowsIndexed = 0;
        bool indexingCompleted = false;

        var indexingTask = Task.Run(async () =>
        {
            using var reader = await cmd.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                var rowData = new Dictionary<string, object>
                {
                    { "Name", reader["Name"] },
                    { "Value", reader["Value"] },
                    { "Skid", reader["Skid"] }
                };
                engine.IndexData("highValueProductsNew", rowData);

                Interlocked.Increment(ref totalRowsIndexed);
            }
            indexingCompleted = true;
        });

        var statusTask = Task.Run(async () =>
        {
            while (!indexingCompleted)
            {
                Console.Write($"\rRows indexed: {totalRowsIndexed}");
                await Task.Delay(500);
            }
            Console.WriteLine($"\rRows indexed: {totalRowsIndexed} (Completed)");
        });

        while (true)
        {
            Console.Write("Enter search keyword (or type 'exit'): ");
            var keyword = Console.ReadLine();
            if (keyword.Equals("exit", StringComparison.OrdinalIgnoreCase))
                break;

            var stopwatch = Stopwatch.StartNew();
            var results = engine.Find("Products", keyword);
            stopwatch.Stop();

            if (results.Count == 0)
                Console.WriteLine("No results found.");
            else
            {
                Console.WriteLine($"\nSearch Results ({results.Count} hits) - searched in {stopwatch.ElapsedMilliseconds} ms:");
                foreach (var row in results)
                {
                    foreach (var kvp in row)
                        Console.WriteLine($"{kvp.Key}: {kvp.Value}");
                    Console.WriteLine("------");
                }
            }
        }

        await indexingTask;
        await statusTask;
        Console.WriteLine("All indexing tasks completed. Exiting program.");
    }
}
