using BarChip.Data.Abstractions;

namespace BarChip.View.Models.Database;

public sealed record DatabaseProviderChoice(DatabaseProvider Provider, string Name, string DescriptionKey, string SuggestedName)
{
    public bool IsLocal => Provider is DatabaseProvider.SQLite or DatabaseProvider.LiteDB;
}
