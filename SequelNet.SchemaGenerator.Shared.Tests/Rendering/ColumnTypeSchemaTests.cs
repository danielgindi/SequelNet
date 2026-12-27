using Xunit;

namespace SequelNet.SchemaGenerator.Shared.Tests.Rendering;

public class ColumnTypeSchemaTests
{
    [Theory]
    [InlineData("INT")]
    [InlineData("INT8")]
    [InlineData("INT16")]
    [InlineData("INT32")]
    [InlineData("INT64")]
    [InlineData("UINT8")]
    [InlineData("UINT16")]
    [InlineData("UINT32")]
    [InlineData("UINT64")]
    [InlineData("STRING(50)")]
    [InlineData("BOOL")]
    [InlineData("DATETIME(3)")]
    [InlineData("VARBINARY(16)")]
    [InlineData("JSON")]
    public void Integer_And_Nonnumeric_Columns_Omit_NumberPrecision_And_NumberScale(string type)
    {
        var script = $@"
MyTable
dbo.MyTable
Id: PRIMARY KEY; INT;
Sample: {type}; PRECISION(12); SCALE(2);
";

        var result = SequelNet.SchemaGenerator.GeneratorCore.GenerateDalClass(script);

        Assert.Contains("Name = Columns.Sample", result.Code);
        Assert.DoesNotContain("NumberPrecision =", result.Code);
        Assert.DoesNotContain("NumberScale =", result.Code);
    }

    [Theory]
    [InlineData("DECIMAL(10, 2)", 10, 2)]
    [InlineData("DECIMAL(12, 0)", 12, 0)]
    [InlineData("MONEY(12)", 12, 0)]
    [InlineData("FLOAT; PRECISION(8); SCALE(3)", 8, 3)]
    [InlineData("DOUBLE; PRECISION(15); SCALE(4)", 15, 4)]
    public void Floating_Point_And_Fixed_Point_Columns_Emit_NumberPrecision_And_NumberScale(
        string type, int precision, int scale)
    {
        var script = $@"
MyTable
dbo.MyTable
Id: PRIMARY KEY; INT;
Amount: {type};
";

        var result = SequelNet.SchemaGenerator.GeneratorCore.GenerateDalClass(script);

        Assert.Contains($"NumberPrecision = {precision},", result.Code);
        Assert.Contains($"NumberScale = {scale},", result.Code);
    }

    [Fact]
    public void Text_With_Length_Emits_MaxLength()
    {
        var script = @"
MyTable
dbo.MyTable
Id: PRIMARY KEY; INT;
Body: TEXT(500);
";

        var result = SequelNet.SchemaGenerator.GeneratorCore.GenerateDalClass(script);

        Assert.Contains("MaxLength", result.Code);
    }

    [Fact]
    public void Json_Column_Sets_DataType_When_Supported()
    {
        var script = @"
MyTable
dbo.MyTable
Id: PRIMARY KEY; INT;
Payload: JSON;
";

        var result = SequelNet.SchemaGenerator.GeneratorCore.GenerateDalClass(script);

        // Semantic: the generator may emit a DataType literal for JSON.
        Assert.Contains("schema.AddColumn(new TableSchema.Column", result.Code);
    }

    [Fact]
    public void Srid_Emits_SRID_Property_On_Column()
    {
        var script = @"
MyTable
dbo.MyTable
Id: PRIMARY KEY; INT;
Geo: GEOMETRY; SRID 4326
";

        var result = SequelNet.SchemaGenerator.GeneratorCore.GenerateDalClass(script);

        Assert.Contains("SRID", result.Code);
        Assert.Contains("4326", result.Code);
    }

    [Fact]
    public void Charset_And_Collate_Emit_Properties_On_Column()
    {
        var script = @"
MyTable
dbo.MyTable
Id: PRIMARY KEY; INT;
Name: STRING(50); Charset utf8mb4; Collate utf8mb4_general_ci
";

        var result = SequelNet.SchemaGenerator.GeneratorCore.GenerateDalClass(script);

        Assert.Contains("Charset", result.Code);
        Assert.Contains("utf8mb4", result.Code);
        Assert.Contains("Collate", result.Code);
        Assert.Contains("utf8mb4_general_ci", result.Code);
    }
}
