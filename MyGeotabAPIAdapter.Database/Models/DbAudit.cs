#nullable enable
using Dapper.Contrib.Extensions;
using System;

namespace MyGeotabAPIAdapter.Database.Models;

[Table("Audit")]
public class DbAudit : IDbEntity
{
    /// <inheritdoc/>
    [Write(false)]
    public string DatabaseTableName => "Audit";
    /// <inheritdoc/>
    [Write(false)]
    public Common.DatabaseWriteOperationType DatabaseWriteOperationType { get; set;}
    [Key]
#pragma warning disable IDE1006 // Naming Styles
    public long id { get; set; }
#pragma warning restore IDE1006 // Naming Styles
    public string GeotabId { get; set; }
    public string? Comment { get; set; }
    public DateTime? DateTime { get; set; }
    public string? Name { get; set; }
    public string? UserName { get; set; }
    public string? Version { get; set; }
    [ChangeTracker]
    public DateTime RecordCreationTimeUtc { get; set; }
}
