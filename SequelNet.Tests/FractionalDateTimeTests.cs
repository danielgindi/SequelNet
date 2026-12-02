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

    [TestCase(null, "")]
    [TestCase(0, "")]
    [TestCase(1, "9")]
    [TestCase(3, "987")]
    [TestCase(6, "987654")]
    [TestCase(7, "9876543")]
    public void ColumnWrites_RespectFractionalSecondsPrecision(int? precision, string fraction)
    {
        var languages = new (LanguageFactory Language, int MaxDigits)[]
        {
            (new MySqlLanguageFactory(new MySqlMode { Version = "8.0.21" }), 6),
            (new MySql2LanguageFactory(new MySql2Mode { Version = "8.0.21" }), 6),
            (new PostgreSQLLanguageFactory(new PostgreSQLMode { Version = "16.0" }), 6),
            (new MsSqlLanguageFactory(new MsSqlVersion { Version = "16.0" }), 7),
            (new OleDbLanguageFactory(), 7)
        };
        var dateTime = new DateTime(2026, 11, 19, 12, 34, 56).AddTicks(9876543);
        var dateTimeOffset = new DateTimeOffset(dateTime.AddHours(2), TimeSpan.FromHours(2));
        var values = new (Type ColumnType, object Value)[]
        {
            (typeof(DateTime), dateTime),
            (typeof(DateTimeOffset), dateTimeOffset),
            (typeof(DateTime), ValueWrapper.From(dateTime)),
            (typeof(DateTimeOffset), ValueWrapper.From(dateTimeOffset)),
            (typeof(DateTime), ValueWrapper.From(ValueWrapper.From(dateTime)))
        };

        foreach (var (language, maxDigits) in languages)
        {
            using var connector = new RenderingConnector(language);
            var expectedFraction = fraction.Length == 0
                ? ""
                : "." + fraction.Substring(0, Math.Min(fraction.Length, maxDigits));
            var expectedValue = $"'2026-11-19 12:34:56{expectedFraction}'";

            foreach (var (columnType, value) in values)
            {
                var schema = new TableSchema("events", null);
                schema.AddColumn(new TableSchema.Column
                {
                    Name = "created_at",
                    Type = columnType,
                    FractionalSecondsPrecision = precision
                });
                var insert = new Query(schema).Insert("created_at", value).BuildCommand(connector);
                var update = new Query(schema).Update("created_at", value).BuildCommand(connector);
                var context = $"{language.GetType().Name}, {value.GetType().Name}, precision {precision}";

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(insert, Does.Contain(expectedValue), context);
                    Assert.That(update, Does.Contain(expectedValue), context);
                }
            }
        }
    }

    private sealed class RenderingConnector : ConnectorBase
    {
        public RenderingConnector(LanguageFactory language)
        {
            Language = language;
        }

        public override LanguageFactory Language { get; }
        public override IConnectorFactory Factory => throw new NotSupportedException();
        public override int ExecuteScript(string querySql) => throw new NotSupportedException();
        public override Task<int> ExecuteScriptAsync(string querySql, CancellationToken? cancellationToken = null) => throw new NotSupportedException();
        public override object GetLastInsertID() => throw new NotSupportedException();
        public override Task<object> GetLastInsertIdAsync() => throw new NotSupportedException();
        public override bool CheckIfTableExists(string tableName) => throw new NotSupportedException();
        public override Task<bool> CheckIfTableExistsAsync(string tableName) => throw new NotSupportedException();
    }
}
