using BarChip.Data.Abstractions;

namespace BarChip.View.Models.Database;

public sealed record DatabaseCreationInfo(DatabaseProvider Provider, string Name);
