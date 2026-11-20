using Xunit;

namespace SequelNet.SchemaGenerator.Shared.Tests.Rendering;

public class DateTimeTypeTests
{
    [Theory]
    [InlineData("DATETIME(0)", "GetDateTime(Columns.When)", 0)]
    [InlineData("DATETIME(3)", "GetDateTime(Columns.When)", 3)]
    [InlineData("DATETIME_UTC(6)", "GetDateTimeUtc(Columns.When)", 6)]
    [InlineData("DATETIME_LOCAL(3)", "GetDateTimeLocal(Columns.When)", 3)]
    [InlineData("DATETIMEOFFSET(7)", "GetDateTimeOffset(Columns.When)", 7)]
    [InlineData("DATETIME(9)", "GetDateTime(Columns.When)", 9)]
    public void FractionalDateTimeKeywords_PreservePrecisionAndReadPath(
        string keyword,
        string reader,
        int precision)
    {
        var result = SequelNet.SchemaGenerator.GeneratorCore.GenerateDalClass($"""
            MyTable
            dbo.MyTable
            Id: PRIMARY KEY; INT;
            When: {keyword};
            """);

        Assert.Contains($"FractionalSecondsPrecision = {precision}", result.Code);
        Assert.Contains(reader, result.Code);
    }

    [Fact]
    public void DateTimeWithoutPrecision_LeavesSchemaPrecisionUnspecified()
    {
        var result = SequelNet.SchemaGenerator.GeneratorCore.GenerateDalClass("""
            MyTable
            dbo.MyTable
            Id: PRIMARY KEY; INT;
            When: DATETIME;
            """);

        Assert.DoesNotContain("FractionalSecondsPrecision", result.Code);
    }

    [Fact]
    public void Read_For_DateTime_Uses_GetDateTime()
    {
        var script = @"
MyTable
dbo.MyTable
Id: PRIMARY KEY; INT;
When: DATETIME;
";

        var result = SequelNet.SchemaGenerator.GeneratorCore.GenerateDalClass(script);

        Assert.Contains("GetDateTime(Columns.When)", result.Code);
    }

    [Fact]
    public void Read_For_Nullable_DateTime_Uses_GetDateTimeOrNull()
    {
        var script = @"
MyTable
dbo.MyTable
Id: PRIMARY KEY; INT;
When: DATETIME; NULLABLE;
";

        var result = SequelNet.SchemaGenerator.GeneratorCore.GenerateDalClass(script);

        Assert.Contains("GetDateTimeOrNull(Columns.When)", result.Code);
    }

    [Fact]
    public void Read_For_DateTimeUtc_Uses_GetDateTimeUtc()
    {
        var script = @"
MyTable
dbo.MyTable
Id: PRIMARY KEY; INT;
When: DATETIME_UTC;
";

        var result = SequelNet.SchemaGenerator.GeneratorCore.GenerateDalClass(script);

        Assert.Contains("GetDateTimeUtc(Columns.When)", result.Code);
    }

    [Fact]
    public void Read_For_Nullable_DateTimeUtc_Uses_GetDateTimeUtcOrNull()
    {
        var script = @"
MyTable
dbo.MyTable
Id: PRIMARY KEY; INT;
When: DATETIME_UTC; NULLABLE;
";

        var result = SequelNet.SchemaGenerator.GeneratorCore.GenerateDalClass(script);

        Assert.Contains("GetDateTimeUtcOrNull(Columns.When)", result.Code);
    }

    [Fact]
    public void Read_For_DateTimeLocal_Uses_GetDateTimeLocal()
    {
        var script = @"
MyTable
dbo.MyTable
Id: PRIMARY KEY; INT;
When: DATETIME_LOCAL;
";

        var result = SequelNet.SchemaGenerator.GeneratorCore.GenerateDalClass(script);

        Assert.Contains("GetDateTimeLocal(Columns.When)", result.Code);
    }

    [Fact]
    public void Read_For_Nullable_DateTimeLocal_Uses_GetDateTimeLocalOrNull()
    {
        var script = @"
MyTable
dbo.MyTable
Id: PRIMARY KEY; INT;
When: DATETIME_LOCAL; NULLABLE;
";

        var result = SequelNet.SchemaGenerator.GeneratorCore.GenerateDalClass(script);

        Assert.Contains("GetDateTimeLocalOrNull(Columns.When)", result.Code);
    }

    [Fact]
    public void Read_For_DateTimeOffset_Uses_GetDateTimeOffset()
    {
        var script = @"
MyTable
dbo.MyTable
Id: PRIMARY KEY; INT;
When: DATETIMEOFFSET;
";

        var result = SequelNet.SchemaGenerator.GeneratorCore.GenerateDalClass(script);

        Assert.Contains("GetDateTimeOffset(Columns.When)", result.Code);
    }

    [Fact]
    public void Read_For_Nullable_DateTimeOffset_Uses_GetDateTimeOffsetOrNull()
    {
        var script = @"
MyTable
dbo.MyTable
Id: PRIMARY KEY; INT;
When: DATETIMEOFFSET; NULLABLE;
";

        var result = SequelNet.SchemaGenerator.GeneratorCore.GenerateDalClass(script);

        Assert.Contains("GetDateTimeOffsetOrNull(Columns.When)", result.Code);
    }

    [Fact]
    public void Read_For_Date_Uses_GetDateTimeUtc()
    {
        var script = @"
MyTable
dbo.MyTable
Id: PRIMARY KEY; INT;
When: DATE;
";

        var result = SequelNet.SchemaGenerator.GeneratorCore.GenerateDalClass(script);

        // DATE is usually treated as DateTime read path.
        Assert.Contains("GetDateTime(Columns.When)", result.Code);
    }

    [Fact]
    public void Read_For_Nullable_Date_Uses_GetDateTimeUtcOrNull()
    {
        var script = @"
MyTable
dbo.MyTable
Id: PRIMARY KEY; INT;
When: DATE; NULLABLE;
";

        var result = SequelNet.SchemaGenerator.GeneratorCore.GenerateDalClass(script);

        Assert.Contains("GetDateTimeOrNull(Columns.When)", result.Code);
    }
    [Theory]
    [InlineData("DATEONLY", "DateOnly", "GetDateOnlyOrNull", "DataType.Date")]
    [InlineData("DATE_ONLY", "DateOnly", "GetDateOnlyOrNull", "DataType.Date")]
    [InlineData("TIMEONLY", "TimeOnly", "GetTimeOnlyOrNull", "DataType.Time")]
    [InlineData("TIME_ONLY", "TimeOnly", "GetTimeOnlyOrNull", "DataType.Time")]
    public void Read_For_NativeDateAndTimeMacros_Uses_NativeTypes(
        string typeKeyword,
        string clrType,
        string readerMethod,
        string schemaType)
    {
        var result = SequelNet.SchemaGenerator.GeneratorCore.GenerateDalClass($"""
            MyTable
            dbo.MyTable
            Id: PRIMARY KEY; INT;
            When: {typeKeyword}; NULLABLE;
            """);

        Assert.Contains($"{clrType}? When", result.Code);
        Assert.Contains($"{readerMethod}(Columns.When)", result.Code);
        Assert.Contains(schemaType, result.Code);
    }
}
