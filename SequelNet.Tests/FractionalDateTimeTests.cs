using SequelNet;
using SequelNet.Connector;

namespace Tests;

public class FractionalDateTimeTests
{
    [Test]
    public void Column_PassesExplicitZeroPrecisionToDataTypeDef()
    {
        var column = new TableSchema.Column
        {
            Type = typeof(DateTime),
            FractionalSecondsPrecision = 0
        };

        Assert.That(column.DataTypeDef.FractionalSecondsPrecision, Is.EqualTo(0));
    }

    [Test]
    public void Connectors_RenderRequestedDateTimePrecision()
    {
        var languages = new (LanguageFactory Language, string WithoutPrecision, string WithPrecision)[]
        {
            (new MySqlLanguageFactory(new MySqlMode { Version = "8.0.21" }), "DATETIME", "DATETIME(3)"),
            (new MySql2LanguageFactory(new MySql2Mode { Version = "8.0.21" }), "DATETIME", "DATETIME(3)"),
            (new PostgreSQLLanguageFactory(new PostgreSQLMode { Version = "16.0" }), "TIMESTAMP", "TIMESTAMP(3)"),
            (new MsSqlLanguageFactory(new MsSqlVersion { Version = "16.0" }), "DATETIME", "DATETIME2(3)"),
            (new OleDbLanguageFactory(), "DATETIME", "DATETIME(3)")
        };

        foreach (var (language, withoutPrecision, withPrecision) in languages)
        {
            var typeDef = new DataTypeDef { Type = DataType.DateTime };
            Assert.That(language.BuildDataTypeDef(typeDef).typeString, Is.EqualTo(withoutPrecision));

            typeDef.FractionalSecondsPrecision = 3;
            Assert.That(language.BuildDataTypeDef(typeDef).typeString, Is.EqualTo(withPrecision));
        }
    }

    [Test]
    public void Connectors_DoNotValidateRequestedPrecision()
    {
        var typeDef = new DataTypeDef
        {
            Type = DataType.DateTime,
            FractionalSecondsPrecision = 9
        };

        var language = new MySqlLanguageFactory(new MySqlMode { Version = "8.0.21" });
        Assert.That(language.BuildDataTypeDef(typeDef).typeString, Is.EqualTo("DATETIME(9)"));
    }

    [Test]
    public void SqlServer_RendersDateTimeOffsetPrecision()
    {
        var language = new MsSqlLanguageFactory(new MsSqlVersion { Version = "16.0" });
        var typeDef = new DataTypeDef
        {
            Type = DataType.DateTimeOffset,
            FractionalSecondsPrecision = 3
        };

        Assert.That(language.BuildDataTypeDef(typeDef).typeString, Is.EqualTo("DATETIMEOFFSET(3)"));
    }

    [Test]
    public void Connectors_PreserveFractionalSecondsInDateTimeValues()
    {
        var value = new DateTime(2026, 11, 19, 12, 34, 56).AddTicks(1234567);
        var sixDigitLanguages = new LanguageFactory[]
        {
            new MySqlLanguageFactory(new MySqlMode { Version = "8.0.21" }),
            new MySql2LanguageFactory(new MySql2Mode { Version = "8.0.21" }),
            new PostgreSQLLanguageFactory(new PostgreSQLMode { Version = "16.0" })
        };

        foreach (var language in sixDigitLanguages)
            Assert.That(language.PrepareValue(null!, value), Is.EqualTo("'2026-11-19 12:34:56.123456'"));

        var sqlServer = new MsSqlLanguageFactory(new MsSqlVersion { Version = "16.0" });
        Assert.That(sqlServer.PrepareValue(null!, value), Is.EqualTo("'2026-11-19 12:34:56.1234567'"));
    }
}
