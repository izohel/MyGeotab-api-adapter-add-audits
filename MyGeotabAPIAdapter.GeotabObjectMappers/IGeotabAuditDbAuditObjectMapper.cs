using Geotab.Checkmate.ObjectModel;
using MyGeotabAPIAdapter.Database.Models;


namespace MyGeotabAPIAdapter.GeotabObjectMappers;
/// <summary>
/// Interface for a class with methods involving mapping between <see cref="Audit"/> and <see cref="DbAudit"/> entities.
/// </summary>
public interface IGeotabAuditDbAuditObjectMapper : ICreateOnlyGeotabObjectMapper<Geotab.Checkmate.ObjectModel.Audit, DbAudit>
{
}
