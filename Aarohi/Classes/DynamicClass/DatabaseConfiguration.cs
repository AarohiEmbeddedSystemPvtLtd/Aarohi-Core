namespace Aarohi.Classes;

public sealed class DatabaseConfiguration
{
    public int Version { get; set; } = 1;
    public SqlType SqlType { get; set; }
    public string DatabaseName { get; set; } = "";
    public string ConnectionString { get; set; } = "";
}
