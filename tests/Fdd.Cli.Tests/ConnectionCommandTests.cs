using Microsoft.Data.Sqlite;

namespace Fdd.Cli.Tests;

public sealed class ConnectionCommandTests : IDisposable
{
    private readonly CliTestBed _bed = new();

    public void Dispose() => _bed.Dispose();

    [Fact]
    public async Task A_connection_is_added_with_the_secret_from_the_hidden_prompt_and_stored_encrypted()
    {
        await _bed.Run("init");
        _bed.Secret = "pat-123";

        var exit = await _bed.Run("connection", "add", "--name", "ado", "--type", "azure-devops", "--url", "https://dev.azure.com/contoso");

        Assert.True(exit == 0, _bed.Error.ToString());
        Assert.Equal(["Personal access token: "], _bed.Prompts);
        Assert.Contains("set its sync mapping", _bed.Out.ToString());
        Assert.DoesNotContain("pat-123", _bed.Out.ToString());

        var stored = ReadColumn("SELECT EncryptedCredentials FROM ExternalConnections");
        Assert.StartsWith("v1:", stored);
        Assert.DoesNotContain("pat-123", stored);
    }

    [Fact]
    public async Task Connections_are_listed_without_secrets()
    {
        await _bed.Run("init");
        _bed.Secret = "pat-123";
        await _bed.Run("connection", "add", "--name", "ado", "--type", "azure-devops", "--url", "https://dev.azure.com/contoso");

        Assert.Equal(0, await _bed.Run("connection", "list"));

        Assert.Contains("ado", _bed.Out.ToString());
        Assert.Contains("no sync", _bed.Out.ToString());
        Assert.DoesNotContain("pat-123", _bed.Out.ToString());
    }

    [Fact]
    public async Task The_secret_can_be_replaced()
    {
        await _bed.Run("init");
        _bed.Secret = "old";
        await _bed.Run("connection", "add", "--name", "ado", "--type", "azure-devops", "--url", "https://dev.azure.com/contoso");
        var before = ReadColumn("SELECT EncryptedCredentials FROM ExternalConnections");

        _bed.Secret = "new";
        Assert.Equal(0, await _bed.Run("connection", "secret", "--name", "ado"));

        Assert.NotEqual(before, ReadColumn("SELECT EncryptedCredentials FROM ExternalConnections"));
    }

    [Fact]
    public async Task Without_an_encryption_key_nothing_is_asked_or_stored()
    {
        await _bed.Run("init");
        _bed.EncryptionKey = null;

        var exit = await _bed.Run("connection", "add", "--name", "ado", "--type", "azure-devops", "--url", "https://dev.azure.com/contoso");

        Assert.Equal(1, exit);
        Assert.Contains("fdd key", _bed.Error.ToString());
        Assert.Empty(_bed.Prompts);
    }

    [Fact]
    public async Task An_attachments_folder_without_credentials_needs_no_encryption_key()
    {
        await _bed.Run("init");
        _bed.EncryptionKey = null;
        var folder = Path.Combine(_bed.DataRoot, "attachments");

        var exit = await _bed.Run("connection", "add", "--name", "attachments", "--type", "file-share", "--url", folder, "--auth", "none");

        Assert.True(exit == 0, _bed.Error.ToString());
        Assert.Empty(_bed.Prompts);
        Assert.Contains("without credentials", _bed.Out.ToString());
        Assert.Equal("", ReadColumn("SELECT EncryptedCredentials FROM ExternalConnections"));
    }

    [Fact]
    public async Task A_person_without_an_admin_role_is_refused()
    {
        await _bed.Run("init", "--preset", "small-team", "--roles", "developer");
        _bed.Secret = "pat-123";

        var exit = await _bed.Run("connection", "add", "--name", "ado", "--type", "azure-devops", "--url", "https://dev.azure.com/contoso");

        Assert.Equal(1, exit);
        Assert.Contains("roles", _bed.Error.ToString());
    }

    [Fact]
    public async Task Connections_need_an_initialized_project()
    {
        Assert.Equal(1, await _bed.Run("connection", "list"));
        Assert.Contains("fdd init", _bed.Error.ToString());
    }

    [Fact]
    public async Task The_key_command_prints_a_new_key_and_how_to_set_it()
    {
        Assert.Equal(0, await _bed.Run("key"));

        var output = _bed.Out.ToString();
        Assert.Contains("FDD_ENCRYPTION_KEY", output);
        var key = output.Split('\n').Select(l => l.Trim()).First(l => l.Length == 44 && l.EndsWith('='));
        Assert.Equal(32, Convert.FromBase64String(key).Length);
    }

    private string ReadColumn(string sql)
    {
        var mcpJson = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(_bed.McpJsonPath))!;
        var args = mcpJson["mcpServers"]!["fdd"]!["args"]!.AsArray().Select(a => a!.GetValue<string>()).ToList();
        using var connection = new SqliteConnection($"Data Source={args[args.IndexOf("--db") + 1]};Pooling=False");
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        return (string)command.ExecuteScalar()!;
    }
}
