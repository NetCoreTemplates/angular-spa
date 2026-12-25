using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using ServiceStack;
using ServiceStack.OrmLite;

namespace MyApp.Tests;

/// <summary>
/// Runs the real App in-memory (Program.cs + all Configure.*.cs) with a new SQLite database and the seeded users.
/// It doesn't use a port, start Node or change your App_Data.
/// </summary>
public class TestApp : WebApplicationFactory<Program>
{
    public const string Password = "p@55wOrd"; // from Configure.Db.Migrations.cs

    readonly string dir = Directory.CreateTempSubdirectory("myapp-tests-").FullName;
    readonly string prevDir = Environment.CurrentDirectory;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        Directory.CreateDirectory(Path.Combine(dir, "App_Data"));
        Environment.CurrentDirectory = dir; // SQLite and Data Protection paths are relative to the current directory
        builder.UseEnvironment("Testing");
        builder.UseContentRoot(dir);
    }

    public JsonApiClient CreateApiClient() => new(CreateClient());

    public async Task<JsonApiClient> CreateApiClientAsync(string userName)
    {
        var client = CreateApiClient();
        await client.PostAsync(new Authenticate { provider = "credentials", UserName = userName, Password = Password });
        return client;
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (!disposing || !Directory.Exists(dir)) return;
        Environment.CurrentDirectory = prevDir;
        OrmLiteConnectionFactory.NamedConnections.Clear(); // static, so would be reused by the next TestApp
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        Directory.Delete(dir, recursive: true);
    }
}
