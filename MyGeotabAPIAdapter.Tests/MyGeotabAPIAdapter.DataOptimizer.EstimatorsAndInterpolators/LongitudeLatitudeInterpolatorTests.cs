using MyGeotabAPIAdapter.Database.Models;
using MyGeotabAPIAdapter.DataOptimizer.EstimatorsAndInterpolators;
using MyGeotabAPIAdapter.Logging;
using MyGeotabAPIAdapter.Geospatial;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Xunit;

namespace MyGeotabAPIAdapter.Tests;

public class GetLagAndLeadDbLogRecordTsTestData : TheoryData<DateTime, IEnumerable<DbLogRecordT>, int, (DbLogRecordT, DbLogRecordT, int)>
{
    public GetLagAndLeadDbLogRecordTsTestData()
    {
        DateTime targetDateTime = DateTime.Now;
        List<DbLogRecordT> dbLogRecordTs = new();

        DbLogRecordT dbLogRecordT1 = new()
        {
            id = 1,
            DateTime = DateTime.Now.AddMinutes(-2)
        };
        dbLogRecordTs.Add(dbLogRecordT1);

        DbLogRecordT dbLogRecordT2 = new()
        {
            id = 2,
            DateTime = DateTime.Now.AddMinutes(-1)
        };
        dbLogRecordTs.Add(dbLogRecordT2);

        DbLogRecordT dbLogRecordT3 = new()
        {
            id = 3,
            DateTime = DateTime.Now.AddMinutes(1)
        };
        dbLogRecordTs.Add(dbLogRecordT3);

        DbLogRecordT dbLogRecordT4 = new()
        {
            id = 4,
            DateTime = DateTime.Now.AddMinutes(2)
        };
        dbLogRecordTs.Add(dbLogRecordT4);

        // DbLogRecordTs ordered chronologically and targetDateTime falls within DateTime range of the DbLogRecordTs.
        Add(targetDateTime, dbLogRecordTs, 0, (dbLogRecordT2, dbLogRecordT3, 0));
    }
}

public class GetLagAndLeadDbLogRecordTsTestData_DbLogRecordTsNotInChronologicalOrder : TheoryData<DateTime, IEnumerable<DbLogRecordT>, int>
{
    public GetLagAndLeadDbLogRecordTsTestData_DbLogRecordTsNotInChronologicalOrder()
    {
        DateTime targetDateTime = DateTime.Now;
        List<DbLogRecordT> dbLogRecordTs = new();

        DbLogRecordT dbLogRecordT1 = new()
        {
            id = 1,
            DateTime = DateTime.Now.AddMinutes(-2)
        };
        dbLogRecordTs.Add(dbLogRecordT1);

        DbLogRecordT dbLogRecordT2 = new()
        {
            id = 2,
            DateTime = DateTime.Now.AddMinutes(-1)
        };
        dbLogRecordTs.Add(dbLogRecordT2);

        DbLogRecordT dbLogRecordT4 = new()
        {
            id = 4,
            DateTime = DateTime.Now.AddMinutes(2)
        };
        dbLogRecordTs.Add(dbLogRecordT4);

        DbLogRecordT dbLogRecordT3 = new()
        {
            id = 3,
            DateTime = DateTime.Now.AddMinutes(1)
        };
        dbLogRecordTs.Add(dbLogRecordT3);

        // DbLogRecordTs NOT ordered chronologically.
        Add(targetDateTime, dbLogRecordTs, 0);
    }
}

public class LongitudeLatitudeInterpolatorTests
{
    readonly ExceptionHelper exceptionHelper = new();

    [Theory]
    [ClassData(typeof(GetLagAndLeadDbLogRecordTsTestData))]
    public void GetLagAndLeadDbLogRecordTs(DateTime targetDateTime, IEnumerable<DbLogRecordT> sortedDbLogRecordTs, int startDbLogRecordTIndex, (DbLogRecordT, DbLogRecordT, int) expected)
    {
        Type type = typeof(LongitudeLatitudeInterpolator);
        object longitudeLatitudeInterpolator = Activator.CreateInstance(type, new GeospatialHelper(exceptionHelper));

        MethodInfo method = type.GetMethods(BindingFlags.NonPublic | BindingFlags.Instance)
            .Where(x => x.Name == "GetLagAndLeadDbLogRecordTs" && !(x.IsPublic))
            .First();

        object returnValue = method.Invoke(longitudeLatitudeInterpolator, new object[] { targetDateTime, sortedDbLogRecordTs, startDbLogRecordTIndex });
        (DbLogRecordT lagDbLogRecordT, DbLogRecordT leadDbLogRecordT, int lagDbLogRecordTIndex) = (ValueTuple<DbLogRecordT, DbLogRecordT, int>)returnValue;
        Assert.Equal(expected.Item1.id, lagDbLogRecordT.id);
        Assert.Equal(expected.Item2.id, leadDbLogRecordT.id);
    }

    [Theory]
    [ClassData(typeof(GetLagAndLeadDbLogRecordTsTestData_DbLogRecordTsNotInChronologicalOrder))]
    public void GetLagAndLeadDbLogRecordTs_DbLogRecordTsNotInChronologicalOrder(DateTime targetDateTime, IEnumerable<DbLogRecordT> sortedDbLogRecordTs, int startDbLogRecordTIndex)
    {
        Type type = typeof(LongitudeLatitudeInterpolator);
        object longitudeLatitudeInterpolator = Activator.CreateInstance(type, new GeospatialHelper(exceptionHelper));

        MethodInfo method = type.GetMethods(BindingFlags.NonPublic | BindingFlags.Instance)
            .Where(x => x.Name == "GetLagAndLeadDbLogRecordTs" && !(x.IsPublic))
            .First();

        Exception exception = Assert.ThrowsAny<Exception>(() => method.Invoke(longitudeLatitudeInterpolator, new object[] { targetDateTime, sortedDbLogRecordTs, startDbLogRecordTIndex }));
        Exception innerException = exception.InnerException;
        Assert.Contains("DbLogRecordTs are not in chronological order. The GetLagAndLeadDbLogRecordTs method requires that the input sortedDbLogRecordTs be in chronological order.", innerException.Message);
    }
}
