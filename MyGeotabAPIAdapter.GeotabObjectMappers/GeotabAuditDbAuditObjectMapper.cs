using Geotab.Checkmate.ObjectModel;
using MyGeotabAPIAdapter.Database;
using MyGeotabAPIAdapter.Database.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace MyGeotabAPIAdapter.GeotabObjectMappers;
/// <summary>
/// Interface for a class with methods involving mapping between <see cref="Audit" /> and <see cref =DbAudit" /> entities.
/// </summary>
public class GeotabAuditDbAuditObjectMapper : IGeotabAuditDbAuditObjectMapper
{
    /// <inheritdoc/>
    public List<DbAudit> CreateEntities(List<Audit> entitiesToMapTo)
    {
        DateTime recordCreationTimeUtc = DateTime.UtcNow;
        List<DbAudit> dbAudits = new List<DbAudit>();
        foreach (Audit entity in entitiesToMapTo)
        {
            var dbAudit = CreateEntity(entity);
            dbAudit.RecordCreationTimeUtc = recordCreationTimeUtc;
            dbAudits.Add(dbAudit);
        }
        return dbAudits;
    }

    /// <inheritdoc/>
    public DbAudit CreateEntity(Audit entityToMapTo)
    {
        DbAudit dbAudit = new ()
        {
            GeotabId = entityToMapTo.Id.ToString(),
            DateTime = entityToMapTo.DateTime,
            Name = entityToMapTo.Name,
            Version = entityToMapTo.Version.ToString(),
            DatabaseWriteOperationType = Common.DatabaseWriteOperationType.Insert,
        };
        if (entityToMapTo.Comment != null)
        {
            dbAudit.Comment = entityToMapTo.Comment;
        }
        if (entityToMapTo.UserName != null)
        {
            dbAudit.UserName = entityToMapTo.UserName;
        }
        return dbAudit;
    }
}
