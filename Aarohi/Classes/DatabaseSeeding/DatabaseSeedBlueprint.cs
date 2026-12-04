namespace Aarohi.Classes.DatabaseSeeding;

public sealed record DatabaseSeedBlueprint(DatabaseSeedTable[] Tables);

public sealed record DatabaseSeedTable(
    string Name,
    string[] Columns,
    string[] Keys,
    string[][] Rows);
