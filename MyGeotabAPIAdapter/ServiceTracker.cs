using MyGeotabAPIAdapter.Database;
using MyGeotabAPIAdapter.Database.Caches;
using MyGeotabAPIAdapter.Database.DataAccess;
using MyGeotabAPIAdapter.Database.EntityPersisters;
using MyGeotabAPIAdapter.Database.Models;
using MyGeotabAPIAdapter.Helpers;
using MyGeotabAPIAdapter.Logging;
using NLog;
using Polly;
using Polly.Retry;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;

namespace MyGeotabAPIAdapter;

/// <summary>
/// A class that helps manage <see cref="T"/> information for all <see cref="AdapterService"/>s.
/// </summary>
internal class ServiceTracker<T> : IServiceTracker<T> where T : class, IDbOServiceTracking, new()
{
    string CurrentClassName { get => $"{GetType().Assembly.GetName().Name}.{GetType().Name} (v{GetType().Assembly.GetName().Version})"; }
    string DefaultErrorMessagePrefix { get => $"{CurrentClassName} process caught an exception"; }

    // Polly-related items:
    const int MaxRetries = 10;
    readonly AsyncRetryPolicy asyncRetryPolicyForDatabaseTransactions;

    bool cacheIsStale = false;
    bool isUpdating = false;
    readonly SemaphoreSlim cacheReloadLock = new(1, 1);

    readonly IDateTimeHelper dateTimeHelper;
    readonly IExceptionHelper exceptionHelper;
    readonly IGenericEntityPersister<T> dbOServiceTrackingEntityPersister;
    readonly IGenericGenericDbObjectCache<T, AdapterGenericDbObjectCache<T>> dbOServiceTrackingObjectCache;
    readonly Logger logger = LogManager.GetCurrentClassLogger();
    readonly IGenericDatabaseUnitOfWorkContext<AdapterDatabaseUnitOfWorkContext> context;

    /// <inheritdoc/>
    public string Id { get; private set; }

    /// <inheritdoc/>
    public bool IsUpdating { get => isUpdating; }

    /// <summary>
    /// Initializes a new instance of the <see cref="ServiceTracker"/> class.
    /// </summary>
    public ServiceTracker(IDateTimeHelper dateTimeHelper, IExceptionHelper exceptionHelper, IGenericEntityPersister<T> dbOServiceTrackingEntityPersister, IGenericGenericDbObjectCache<T, AdapterGenericDbObjectCache<T>> dbOServiceTrackingObjectCache, IGenericDatabaseUnitOfWorkContext<AdapterDatabaseUnitOfWorkContext> context)
    {
        this.dateTimeHelper = dateTimeHelper;
        this.exceptionHelper = exceptionHelper;
        this.dbOServiceTrackingEntityPersister = dbOServiceTrackingEntityPersister;
        this.dbOServiceTrackingObjectCache = dbOServiceTrackingObjectCache;
        this.context = context;

        // Setup a database transaction retry policy.
        asyncRetryPolicyForDatabaseTransactions = DatabaseResilienceHelper.CreateAsyncRetryPolicyForDatabaseTransactions<Exception>(logger);

        InitializeDbOServiceTrackingListAsync().Wait();

        Id = Guid.NewGuid().ToString();
        logger.Debug($"{nameof(ServiceTracker<T>)} [Id: {Id}] created.");
    }

    /// <inheritdoc/>
    public async Task<PrerequisiteServiceOperationCheckResult> CheckOperationOfPrerequisiteServicesAsync(List<AdapterService> prerequisiteServices, bool includeCheckForWhetherServicesHaveProcessedAnyData = false)
    {
        bool allPrerequisiteServicesRunning = true;
        List<AdapterService> servicesNeverRun = new();
        List<AdapterService> servicesNotRunning = new();
        List<AdapterService> servicesWithNoDataProcessed = new();

        foreach (AdapterService prerequisiteService in prerequisiteServices)
        {
            bool serviceHasBeenRun = await ServiceHasBeenRunAsync(prerequisiteService);
            if (serviceHasBeenRun == false)
            {
                allPrerequisiteServicesRunning = false;
                servicesNeverRun.Add(prerequisiteService);
            }

            bool serviceIsRunning = await ServiceIsRunningAsync(prerequisiteService);
            if (serviceIsRunning == false)
            {
                allPrerequisiteServicesRunning = false;
                servicesNotRunning.Add(prerequisiteService);
            }

            if (includeCheckForWhetherServicesHaveProcessedAnyData == true)
            {
                bool serviceHasProcessedData = await ServiceHasProcessedDataAsync(prerequisiteService);
                if (serviceHasProcessedData == false)
                {
                    servicesWithNoDataProcessed.Add(prerequisiteService);
                }
            }
        }

        PrerequisiteServiceOperationCheckResult result = new(allPrerequisiteServicesRunning, servicesNeverRun, servicesNotRunning, servicesWithNoDataProcessed);
        return result;
    }

    /// <inheritdoc/>
    public async Task<T> GetBinaryDataServiceInfoAsync()
    {
        await ReloadDbOServiceTrackingObjectCacheIfStaleAsync();
        T dbOServiceTracking = await dbOServiceTrackingObjectCache.GetObjectAsync(AdapterService.BinaryDataProcessor.ToString());
        return dbOServiceTracking;
    }

    /// <inheritdoc/>
    public async Task<T> GetChargeEventServiceInfoAsync()
    {
        await ReloadDbOServiceTrackingObjectCacheIfStaleAsync();
        T dbOServiceTracking = await dbOServiceTrackingObjectCache.GetObjectAsync(AdapterService.ChargeEventProcessor.ToString());
        return dbOServiceTracking;
    }

    /// <inheritdoc/>
    public async Task<T> GetDatabaseMaintenanceService2InfoAsync()
    {
        await ReloadDbOServiceTrackingObjectCacheIfStaleAsync();
        T dbOServiceTracking = await dbOServiceTrackingObjectCache.GetObjectAsync(AdapterService.DatabaseMaintenanceService2.ToString());
        return dbOServiceTracking;
    }

    /// <inheritdoc/>
    public async Task<List<T>> GetDbOServiceTrackingListAsync()
    {
        await ReloadDbOServiceTrackingObjectCacheIfStaleAsync();
        List<T> result = await dbOServiceTrackingObjectCache.GetObjectsAsync();
        return result;
    }

    /// <inheritdoc/>
    public async Task<T> GetDbOServiceTrackingRecordAsync(AdapterService adapterService)
    {
        await ReloadDbOServiceTrackingObjectCacheIfStaleAsync();
        T dbOServiceTracking = await dbOServiceTrackingObjectCache.GetObjectAsync(adapterService.ToString());
        return dbOServiceTracking;
    }

    /// <inheritdoc/>
    public async Task<T> GetDebugDataServiceInfoAsync()
    {
        await ReloadDbOServiceTrackingObjectCacheIfStaleAsync();
        T dbOServiceTracking = await dbOServiceTrackingObjectCache.GetObjectAsync(AdapterService.DebugDataProcessor.ToString());
        return dbOServiceTracking;
    }

    /// <inheritdoc/>
    public async Task<T> GetDeviceServiceInfoAsync()
    {
        await ReloadDbOServiceTrackingObjectCacheIfStaleAsync();
        T dbOServiceTracking = await dbOServiceTrackingObjectCache.GetObjectAsync(AdapterService.DeviceProcessor.ToString());
        return dbOServiceTracking;
    }

    /// <inheritdoc/>
    public async Task<T> GetDeviceService2InfoAsync()
    {
        await ReloadDbOServiceTrackingObjectCacheIfStaleAsync();
        T dbOServiceTracking = await dbOServiceTrackingObjectCache.GetObjectAsync(AdapterService.DeviceProcessor2.ToString());
        return dbOServiceTracking;
    }

    /// <inheritdoc/>
    public async Task<T> GetDeviceStatusInfoServiceInfoAsync()
    {
        await ReloadDbOServiceTrackingObjectCacheIfStaleAsync();
        T dbOServiceTracking = await dbOServiceTrackingObjectCache.GetObjectAsync(AdapterService.DeviceStatusInfoProcessor.ToString());
        return dbOServiceTracking;
    }

    /// <inheritdoc/>
    public async Task<T> GetDiagnosticServiceInfoAsync()
    {
        await ReloadDbOServiceTrackingObjectCacheIfStaleAsync();
        T dbOServiceTracking = await dbOServiceTrackingObjectCache.GetObjectAsync(AdapterService.DiagnosticProcessor.ToString());
        return dbOServiceTracking;
    }

    /// <inheritdoc/>
    public async Task<T> GetDiagnosticService2InfoAsync()
    {
        await ReloadDbOServiceTrackingObjectCacheIfStaleAsync();
        T dbOServiceTracking = await dbOServiceTrackingObjectCache.GetObjectAsync(AdapterService.DiagnosticProcessor2.ToString());
        return dbOServiceTracking;
    }

    /// <inheritdoc/>
    public async Task<T> GetDriverChangeServiceInfoAsync()
    {
        await ReloadDbOServiceTrackingObjectCacheIfStaleAsync();
        T dbOServiceTracking = await dbOServiceTrackingObjectCache.GetObjectAsync(AdapterService.DriverChangeProcessor.ToString());
        return dbOServiceTracking;
    }

    /// <inheritdoc/>
    public async Task<T> GetDutyStatusAvailabilityServiceInfoAsync()
    {
        await ReloadDbOServiceTrackingObjectCacheIfStaleAsync();
        T dbOServiceTracking = await dbOServiceTrackingObjectCache.GetObjectAsync(AdapterService.DutyStatusAvailabilityProcessor.ToString());
        return dbOServiceTracking;
    }

    /// <inheritdoc/>
    public async Task<T> GetDutyStatusLogServiceInfoAsync()
    {
        await ReloadDbOServiceTrackingObjectCacheIfStaleAsync();
        T dbOServiceTracking = await dbOServiceTrackingObjectCache.GetObjectAsync(AdapterService.DutyStatusLogProcessor.ToString());
        return dbOServiceTracking;
    }

    /// <inheritdoc/>
    public async Task<T> GetDVIRLogServiceInfoAsync()
    {
        await ReloadDbOServiceTrackingObjectCacheIfStaleAsync();
        T dbOServiceTracking = await dbOServiceTrackingObjectCache.GetObjectAsync(AdapterService.DVIRLogProcessor.ToString());
        return dbOServiceTracking;
    }

    /// <inheritdoc/>
    public async Task<T> GetExceptionEventServiceInfoAsync()
    {
        await ReloadDbOServiceTrackingObjectCacheIfStaleAsync();
        T dbOServiceTracking = await dbOServiceTrackingObjectCache.GetObjectAsync(AdapterService.ExceptionEventProcessor.ToString());
        return dbOServiceTracking;
    }

    /// <inheritdoc/>
    public async Task<T> GetFaultDataLocationService2InfoAsync()
    {
        await ReloadDbOServiceTrackingObjectCacheIfStaleAsync();
        T dbOServiceTracking = await dbOServiceTrackingObjectCache.GetObjectAsync(AdapterService.FaultDataLocationService2.ToString());
        return dbOServiceTracking;
    }

    /// <inheritdoc/>
    public async Task<T> GetFaultDataServiceInfoAsync()
    {
        await ReloadDbOServiceTrackingObjectCacheIfStaleAsync();
        T dbOServiceTracking = await dbOServiceTrackingObjectCache.GetObjectAsync(AdapterService.FaultDataProcessor.ToString());
        return dbOServiceTracking;
    }

    /// <inheritdoc/>
    public async Task<T> GetFaultDataService2InfoAsync()
    {
        await ReloadDbOServiceTrackingObjectCacheIfStaleAsync();
        T dbOServiceTracking = await dbOServiceTrackingObjectCache.GetObjectAsync(AdapterService.FaultDataProcessor2.ToString());
        return dbOServiceTracking;
    }

    /// <inheritdoc/>
    public async Task<T> GetLogRecordServiceInfoAsync()
    {
        await ReloadDbOServiceTrackingObjectCacheIfStaleAsync();
        T dbOServiceTracking = await dbOServiceTrackingObjectCache.GetObjectAsync(AdapterService.LogRecordProcessor.ToString());
        return dbOServiceTracking;
    }

    /// <inheritdoc/>
    public async Task<T> GetLogRecordService2InfoAsync()
    {
        await ReloadDbOServiceTrackingObjectCacheIfStaleAsync();
        T dbOServiceTracking = await dbOServiceTrackingObjectCache.GetObjectAsync(AdapterService.LogRecordProcessor2.ToString());
        return dbOServiceTracking;
    }

    /// <inheritdoc/>
    public async Task<T> GetRuleServiceInfoAsync()
    {
        await ReloadDbOServiceTrackingObjectCacheIfStaleAsync();
        T dbOServiceTracking = await dbOServiceTrackingObjectCache.GetObjectAsync(AdapterService.RuleProcessor.ToString());
        return dbOServiceTracking;
    }

    /// <inheritdoc/>
    public async Task<T> GetStatusDataLocationService2InfoAsync()
    {
        await ReloadDbOServiceTrackingObjectCacheIfStaleAsync();
        T dbOServiceTracking = await dbOServiceTrackingObjectCache.GetObjectAsync(AdapterService.StatusDataLocationService2.ToString());
        return dbOServiceTracking;
    }

    /// <inheritdoc/>
    public async Task<T> GetStatusDataServiceInfoAsync()
    {
        await ReloadDbOServiceTrackingObjectCacheIfStaleAsync();
        T dbOServiceTracking = await dbOServiceTrackingObjectCache.GetObjectAsync(AdapterService.StatusDataProcessor.ToString());
        return dbOServiceTracking;
    }

    /// <inheritdoc/>
    public async Task<T> GetStatusDataService2InfoAsync()
    {
        await ReloadDbOServiceTrackingObjectCacheIfStaleAsync();
        T dbOServiceTracking = await dbOServiceTrackingObjectCache.GetObjectAsync(AdapterService.StatusDataProcessor2.ToString());
        return dbOServiceTracking;
    }

    /// <inheritdoc/>
    public async Task<T> GetTripServiceInfoAsync()
    {
        await ReloadDbOServiceTrackingObjectCacheIfStaleAsync();
        T dbOServiceTracking = await dbOServiceTrackingObjectCache.GetObjectAsync(AdapterService.TripProcessor.ToString());
        return dbOServiceTracking;
    }

    /// <inheritdoc/>
    public async Task<T> GetUserServiceInfoAsync()
    {
        await ReloadDbOServiceTrackingObjectCacheIfStaleAsync();
        T dbOServiceTracking = await dbOServiceTrackingObjectCache.GetObjectAsync(AdapterService.UserProcessor.ToString());
        return dbOServiceTracking;
    }

    /// <inheritdoc/>
    public async Task<T> GetUserService2InfoAsync()
    {
        await ReloadDbOServiceTrackingObjectCacheIfStaleAsync();
        T dbOServiceTracking = await dbOServiceTrackingObjectCache.GetObjectAsync(AdapterService.UserProcessor2.ToString());
        return dbOServiceTracking;
    }

    /// <inheritdoc/>
    public async Task<T> GetZoneServiceInfoAsync()
    {
        await ReloadDbOServiceTrackingObjectCacheIfStaleAsync();
        T dbOServiceTracking = await dbOServiceTrackingObjectCache.GetObjectAsync(AdapterService.ZoneProcessor.ToString());
        return dbOServiceTracking;
    }

    /// <inheritdoc/>
    public async Task<T> GetZoneService2InfoAsync()
    {
        await ReloadDbOServiceTrackingObjectCacheIfStaleAsync();
        T dbOServiceTracking = await dbOServiceTrackingObjectCache.GetObjectAsync(AdapterService.ZoneProcessor2.ToString());
        return dbOServiceTracking;
    }

    /// <inheritdoc/>
    public async Task<T> GetZoneTypeServiceInfoAsync()
    {
        await ReloadDbOServiceTrackingObjectCacheIfStaleAsync();
        T dbOServiceTracking = await dbOServiceTrackingObjectCache.GetObjectAsync(AdapterService.ZoneTypeProcessor.ToString());
        return dbOServiceTracking;
    }

    /// <inheritdoc/>
    public async Task<T> GetZoneTypeService2InfoAsync()
    {
        await ReloadDbOServiceTrackingObjectCacheIfStaleAsync();
        T dbOServiceTracking = await dbOServiceTrackingObjectCache.GetObjectAsync(AdapterService.ZoneTypeProcessor2.ToString());
        return dbOServiceTracking;
    }

    /// <inheritdoc/>
    public async Task InitializeDbOServiceTrackingListAsync()
    {
        await dbOServiceTrackingObjectCache.InitializeAsync(Databases.AdapterDatabase);

        // Make sure that a OServiceTracking record exists for each of the services. For any that don't have a record (e.g. when the application is run for the first time), create a new record.
        List<T> dbOServiceTrackingsToPersist = new();
        Array services = Enum.GetValues(typeof(AdapterService));
        foreach (object service in services)
        {
            T existingService = await dbOServiceTrackingObjectCache.GetObjectAsync(service.ToString());
            if (existingService == null)
            {
                T newDbOServiceTracking = new()
                {
                    DatabaseWriteOperationType = Common.DatabaseWriteOperationType.Insert,
                    ServiceId = service.ToString(),
                    RecordLastChangedUtc = DateTime.UtcNow
                };
                dbOServiceTrackingsToPersist.Add(newDbOServiceTracking);
            }
        }

        if (dbOServiceTrackingsToPersist.Any())
        {
            using (CancellationTokenSource cancellationTokenSource = new())
            {
                await asyncRetryPolicyForDatabaseTransactions.ExecuteAsync(async pollyContext =>
                {
                    using (UnitOfWork uow = context.CreateUnitOfWork(Databases.AdapterDatabase))
                    {
                        try
                        {
                            await PersistDbOServiceTrackingRecordsToDatabaseAsync(context, dbOServiceTrackingsToPersist);

                            // Commit transactions:
                            await uow.CommitAsync();
                        }
                        catch (Exception ex)
                        {
                            exceptionHelper.LogException(ex, NLogLogLevelName.Error, DefaultErrorMessagePrefix);
                            await uow.RollBackAsync();
                            throw;
                        }
                    }
                }, new Context());
            }
            await ReloadDbOServiceTrackingObjectCacheIfStaleAsync();
        }
    }

    /// <summary>
    /// Persists the <paramref name="dbOServiceTrackingsToPersist"/> to database.
    /// </summary>
    /// <param name="context">The <see cref="AdapterDatabaseUnitOfWorkContext"/> to use.</param>
    /// <param name="dbOServiceTrackingsToPersist">The list of <see cref="T"/> entities to persist to database.</param>
    /// <returns></returns>
    async Task PersistDbOServiceTrackingRecordsToDatabaseAsync(IGenericDatabaseUnitOfWorkContext<AdapterDatabaseUnitOfWorkContext> context, List<T> dbOServiceTrackingsToPersist)
    {
        if (dbOServiceTrackingsToPersist.Any())
        {
            using (CancellationTokenSource cancellationTokenSource = new())
            {
                await WaitIfUpdatingAsync();
                isUpdating = true;
                await dbOServiceTrackingEntityPersister.PersistEntitiesToDatabaseAsync(context, dbOServiceTrackingsToPersist, cancellationTokenSource, Logging.LogLevel.Debug);
                isUpdating = false;
            }
            cacheIsStale = true;
        }
    }

    /// <summary>
    /// Reloads the <see cref="dbOServiceTrackingObjectCache"/> if it has been flagged as stale.
    /// </summary>
    /// <returns></returns>
    async Task ReloadDbOServiceTrackingObjectCacheIfStaleAsync()
    {
        // Abort if cache is current.
        if (cacheIsStale == false)
        {
            return;
        }

        await cacheReloadLock.WaitAsync();
        try
        {
            if (cacheIsStale == true)
            {
                await dbOServiceTrackingObjectCache.UpdateAsync(true);
                cacheIsStale = false;
            }
        }
        finally
        {
            cacheReloadLock.Release();
        }
    }

    /// <inheritdoc/>
    public async Task<bool> ServiceHasBeenRunAsync(AdapterService adapterService)
    {
        T dbOServiceTracking = await GetDbOServiceTrackingRecordAsync(adapterService);
        return dbOServiceTracking.EntitiesHaveBeenProcessed;
    }

    /// <inheritdoc/>
    public async Task<bool> ServiceHasProcessedDataAsync(AdapterService adapterService)
    {
        T dbOServiceTracking = await GetDbOServiceTrackingRecordAsync(adapterService);
        if (dbOServiceTracking.LastProcessedFeedVersion != null)
        {
            return true;
        }
        return false;
    }

    /// <inheritdoc/>
    public async Task<bool> ServiceIsRunningAsync(AdapterService adapterService)
    {
        const int CutoffDays = 2;
        T dbOServiceTracking = await GetDbOServiceTrackingRecordAsync(adapterService);
        DateTime processorLastProcessedEntitiesUtc = (DateTime)dbOServiceTracking.EntitiesLastProcessedUtc;
        bool processorIsRunning = !dateTimeHelper.TimeIntervalHasElapsed(processorLastProcessedEntitiesUtc, DateTimeIntervalType.Days, CutoffDays);
        return processorIsRunning;
    }

#nullable enable
    /// <inheritdoc/>
    public async Task UpdateDbOServiceTrackingRecordAsync(IGenericDatabaseUnitOfWorkContext<AdapterDatabaseUnitOfWorkContext> context, AdapterService adapterService, DateTime? entitiesLastProcessedUtc = null, long? lastProcessedFeedVersion = null)
    {
        T dbOServiceTrackingToUpdate = await GetDbOServiceTrackingRecordAsync(adapterService);

        if (entitiesLastProcessedUtc != null)
        {
            dbOServiceTrackingToUpdate.EntitiesLastProcessedUtc = entitiesLastProcessedUtc;
        }

        if (lastProcessedFeedVersion != null)
        {
            dbOServiceTrackingToUpdate.LastProcessedFeedVersion = lastProcessedFeedVersion;
        }

        dbOServiceTrackingToUpdate.RecordLastChangedUtc = DateTime.UtcNow;
        dbOServiceTrackingToUpdate.DatabaseWriteOperationType = Common.DatabaseWriteOperationType.Update;

        List<T> dbOServiceTrackingsToUpdate = new()
        {
            dbOServiceTrackingToUpdate
        };
        await PersistDbOServiceTrackingRecordsToDatabaseAsync(context, dbOServiceTrackingsToUpdate);
    }
#nullable disable

#nullable enable
    /// <inheritdoc/>
    public async Task UpdateDbOServiceTrackingRecordAsync(IGenericDatabaseUnitOfWorkContext<AdapterDatabaseUnitOfWorkContext> context, AdapterService adapterService, string? adapterVersion = null, string? adapterMachineName = null)
    {
        T dbOServiceTrackingToUpdate = await GetDbOServiceTrackingRecordAsync(adapterService);

        if (adapterVersion != null)
        {
            dbOServiceTrackingToUpdate.AdapterVersion = adapterVersion;
        }

        if (adapterMachineName != null)
        {
            dbOServiceTrackingToUpdate.AdapterMachineName = adapterMachineName;
        }

        dbOServiceTrackingToUpdate.RecordLastChangedUtc = DateTime.UtcNow;
        dbOServiceTrackingToUpdate.DatabaseWriteOperationType = Common.DatabaseWriteOperationType.Update;

        List<T> dbOServiceTrackingsToUpdate = new()
        {
            dbOServiceTrackingToUpdate
        };
        await PersistDbOServiceTrackingRecordsToDatabaseAsync(context, dbOServiceTrackingsToUpdate);
    }
#nullable disable

    /// <inheritdoc/>
    public async Task WaitIfUpdatingAsync()
    {
        while (isUpdating)
        {
            await Task.Delay(25);
        }
    }
}
