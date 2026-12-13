using System;
using System.Text;
using System.Linq;
using SequelNet.Sql.Spatial;

namespace SequelNet.Connector;

public class MySql2LanguageFactory : LanguageFactory
{
    public MySql2LanguageFactory(MySql2Mode mySqlMode)
    {
        _MySqlMode = mySqlMode;
    }

    public override string LengthOfString(string value)
    {
        return @"CHAR_LENGTH(" + value + ")";
    }

    #region Versioning

    private MySql2Mode _MySqlMode;

    bool? _IsBefore5_0_3 = null;
    private bool IsBefore5_0_3()
    {
        if (_IsBefore5_0_3 == null)
        {
            _IsBefore5_0_3 = IsVersionBefore("5.0.3");
        }
        return _IsBefore5_0_3.Value;
    }

    bool? _IsBefore5_7 = null;
    private bool IsBefore5_7()
    {
        if (_IsBefore5_7 == null)
        {
            _IsBefore5_7 = IsVersionBefore("5.7");
        }
        return _IsBefore5_7.Value;
    }

    bool? _IsBefore8_0 = null;
    private bool IsBefore8_0()
    {
        if (_IsBefore8_0 == null)
        {
            _IsBefore8_0 = IsVersionBefore("8.0");
        }
        return _IsBefore8_0.Value;
    }

    bool? _IsBefore8_0_17 = null;
    private bool IsBefore8_0_17()
    {
        if (_IsBefore8_0_17 == null)
        {
            _IsBefore8_0_17 = IsVersionBefore("8.0.17");
        }
        return _IsBefore8_0_17.Value;
    }

    bool? _IsBefore8_0_21 = null;
    private bool IsBefore8_0_21()
    {
        if (_IsBefore8_0_21 == null)
        {
            _IsBefore8_0_21 = IsVersionBefore("8.0.21");
        }
        return _IsBefore8_0_21.Value;
    }

    private bool IsVersionBefore(string version)
    {
        var current = _MySqlMode.ParsedVersion;

        // An unknown version cannot establish that the server predates a feature.
        return current != null &&
            System.Version.TryParse(version, out var threshold) && current < threshold;
    }

    private void EnsureJsonSupport(string minimumVersion, string feature)
    {
        if (IsVersionBefore(minimumVersion))
            throw new NotSupportedException($"{feature} requires MySQL {minimumVersion} or later");
    }

    #endregion

    #region Syntax

    public override void BuildSelectLockClause(
        QueryHint lockHint,
        LockWaitMode waitMode,
        StringBuilder sb)
    {
        if (lockHint == QueryHint.None)
            return;

        if ((waitMode != LockWaitMode.Wait || lockHint == QueryHint.ForShare) &&
            IsVersionBefore("8.0.1"))
            throw new NotSupportedException("FOR SHARE, NOWAIT, and SKIP LOCKED require MySQL 8.0.1 or later.");

        if (lockHint == QueryHint.ForUpdate)
            sb.Append(" FOR UPDATE");
        else if (lockHint == QueryHint.LockInShareMode && waitMode == LockWaitMode.Wait)
            sb.Append(" LOCK IN SHARE MODE");
        else
            sb.Append(" FOR SHARE");

        if (waitMode == LockWaitMode.NoWait)
            sb.Append(" NOWAIT");
        else if (waitMode == LockWaitMode.SkipLocked)
            sb.Append(" SKIP LOCKED");
    }

    public override Func<Query, ConnectorBase, Exception, int> OnExecuteNonQueryException => (qry, conn, ex) =>
    {
        if (ex is MySqlConnector.MySqlException myex &&
            myex.Number == 1054 &&
            qry.QueryMode == QueryMode.AlterTable &&
            qry.AlterTableSteps.Any(x =>
                (x.Type == AlterTableType.AddColumn || x.Type == AlterTableType.ChangeColumn) &&
                !x.IgnoreColumnPosition) == true)
        {
            for (int i = 0; i < qry.AlterTableSteps.Count; i++)
            {
                var step = qry.AlterTableSteps[i];

                if (step.Type == AlterTableType.AddColumn || step.Type == AlterTableType.ChangeColumn)
                {
                    step.IgnoreColumnPosition = true;

                    qry.AlterTableSteps[i] = step;
                }
            }

            return qry.Execute(conn);
        }

        throw ex;
    };

    public override Func<Query, ConnectorBase, Exception, System.Threading.Tasks.Task<int>> OnExecuteNonQueryExceptionAsync => (qry, conn, ex) =>
    {
        if (ex is MySqlConnector.MySqlException myex &&
            myex.Number == 1054 &&
            qry.QueryMode == QueryMode.AlterTable &&
            qry.AlterTableSteps.Any(x =>
                (x.Type == AlterTableType.AddColumn || x.Type == AlterTableType.ChangeColumn) &&
                !x.IgnoreColumnPosition) == true)
        {
            for (int i = 0; i < qry.AlterTableSteps.Count; i++)
            {
                var step = qry.AlterTableSteps[i];

                if (step.Type == AlterTableType.AddColumn || step.Type == AlterTableType.ChangeColumn)
                {
                    step.IgnoreColumnPosition = true;

                    qry.AlterTableSteps[i] = step;
                }
            }

            return qry.ExecuteNonQueryAsync(conn);
        }

        throw ex;
    };

    public override bool UpdateFromInsteadOfJoin => false;
    public override bool UpdateJoinRequiresFromLeftTable => false;

    public override bool GroupBySupportsOrdering => IsVersionBefore("8.0.13");

    public override bool DeleteSupportsIgnore => true;
    public override bool InsertSupportsIgnore => true;
    public override bool InsertSupportsOnConflictDoUpdate => true;
    public override bool UpdateSupportsIgnore => true;

    public override bool SupportsColumnComment => true;
    public override ColumnSRIDLocationMode ColumnSRIDLocation => ColumnSRIDLocationMode.AfterNullability;

    public override string ChangeColumnCommandName => "CHANGE";
    public override string DropForeignKeyCommandName => "DROP FOREIGN KEY";
    public override string AlterTableAddIndexCommandName => "ADD";

    public override int VarCharMaxLength
    {
        get
        {
            if (!IsBefore5_0_3())
            {
                return 21845;
            }
            else
            {
                return 255;
            }
        }
    }

    public override string UtcNow()
    {
        return @"UTC_TIMESTAMP()";
    }

    public override void BuildConvertUtcToTz(
        ValueWrapper value, ValueWrapper timeZone,
        StringBuilder sb, ConnectorBase conn, Query relatedQuery)
    {
        sb.Append("CONVERT_TZ(");
        value.Build(sb, conn, relatedQuery);
        sb.Append(",'UTC',");
        timeZone.Build(sb, conn, relatedQuery);
        sb.Append(")");
    }

    public override string DateTimeFormat(string date, Phrases.DateTimeFormat.FormatOptions format)
    {
        switch (format)
        {
            case Phrases.DateTimeFormat.FormatOptions.IsoDateTime:
                return $"DATE_FORMAT({date}, '%Y-%m-%dT%T')";

            case Phrases.DateTimeFormat.FormatOptions.IsoDateTimeFFF:
                return $"LEFT(DATE_FORMAT({date}, '%Y-%m-%dT%T.%f'), 23)";

            case Phrases.DateTimeFormat.FormatOptions.IsoDateTimeZ:
                return $"DATE_FORMAT({date}, '%Y-%m-%dT%TZ')";

            case Phrases.DateTimeFormat.FormatOptions.IsoDateTimeFFFZ:
                return $"CONCAT(LEFT(DATE_FORMAT({date}, '%Y-%m-%dT%T.%f'), 23), 'Z')";

            case Phrases.DateTimeFormat.FormatOptions.IsoDate:
                return $"DATE_FORMAT({date}, '%Y-%m-%d')";

            case Phrases.DateTimeFormat.FormatOptions.IsoTime:
                return $"DATE_FORMAT({date}, '%T')";

            case Phrases.DateTimeFormat.FormatOptions.IsoTimeFFF:
                return $"LEFT(DATE_FORMAT({date}, '%T.%f'), 12)";

            case Phrases.DateTimeFormat.FormatOptions.IsoYearMonth:
                return $"DATE_FORMAT({date}, '%Y-%m')";

            default:
                throw new NotImplementedException($"DateTimeFormat with format {format} has not been implemented for this connector");
        }
    }

    public override string ST_X(string pt)
    {
        if (!IsBefore5_7())
        {
            return "ST_X(" + pt + ")";
        }
        else
        {
            return "X(" + pt + ")";
        }
    }

    public override string ST_Y(string pt)
    {
        if (!IsBefore5_7())
        {
            return "ST_Y(" + pt + ")";
        }
        else
        {
            return "Y(" + pt + ")";
        }
    }

    public override string ST_Contains(string g1, string g2)
    {
        if (!IsBefore5_7())
        {
            return "ST_Contains(" + g1 + ", " + g2 + ")";
        }
        else
        {
            return "MBRContains(" + g1 + ", " + g2 + ")";
        }
    }

    public override string ST_Distance(string g1, string g2)
    {
        return "ST_Distance(" + g1 + ", " + g2 + ")";
    }

    public override string ST_Distance_Sphere(string g1, string g2)
    {
        return "ST_Distance_Sphere(" + g1 + ", " + g2 + ")";
    }

    public override string ST_GeomFromText(string text, string srid = null, bool literalText = false)
    {
        if (!literalText)
            text = PrepareValue(text);

        if (!IsBefore5_7())
        {
            return "ST_GeomFromText(" + text + (string.IsNullOrEmpty(srid) ? "" : "," + srid) + ")";
        }
        else
        {
            return "GeomFromText(" + text + (string.IsNullOrEmpty(srid) ? "" : "," + srid) + ")";
        }
    }

    public override string ST_GeogFromText(string text, string srid = null, bool literalText = false)
    {
        return ST_GeomFromText(text, srid, literalText);
    }

    public override void BuildConflictColumnUpdate(
        StringBuilder sb, ConnectorBase conn,
        ConflictColumn column, Query relatedQuery)
    {
        sb.Append("VALUES(" + WrapFieldName(column.Column) + ")");
    }

    public override void BuildOnConflictDoUpdate(StringBuilder outputBuilder, ConnectorBase conn, OnConflict conflict, Query relatedQuery)
    {
        outputBuilder.Append(" ON DUPLICATE KEY UPDATE ");

        bool first = true;
        foreach (var set in conflict.Updates)
        {
            if (first) first = false;
            else outputBuilder.Append(",");

            outputBuilder.Append(conn.Language.WrapFieldName(set.ColumnName));
            outputBuilder.Append("=");

            set.BuildSecond(outputBuilder, conn, relatedQuery);
        }
    }

    public override void BuildNullSafeEqualsTo(
        Where where,
        bool negate,
        StringBuilder outputBuilder,
        Where.BuildContext context)
    {
        if (negate)
            outputBuilder.Append(@" NOT ");

        where.BuildSingleValueFirst(outputBuilder, context);

        outputBuilder.Append(@" <=> ");

        where.BuildSingleValueSecond(outputBuilder, context);
    }

    public override void BuildLimitOffset(
        Query query,
        bool top,
        StringBuilder outputBuilder)
    {
        if (top)
            return;

        var withOffset = query.Offset > 0 && query.QueryMode == QueryMode.Select;

        // OFFSET is not supported without LIMIT
        if (query.Limit > 0 || withOffset)
        {
            outputBuilder.Append(" LIMIT ");
            outputBuilder.Append(query.Limit);
            outputBuilder.Append(' ');

            if (withOffset)
            {
                outputBuilder.Append("OFFSET ");
                outputBuilder.Append(query.Offset);
                outputBuilder.Append(' ');
            }
        }
    }

    public override void BuildCreateIndex(
        TableSchema.Index index,
        StringBuilder outputBuilder,
        Query qry,
        ConnectorBase conn)
    {
        if (index.Mode == TableSchema.IndexMode.PrimaryKey)
        {
            outputBuilder.Append("CONSTRAINT ");

            if (!string.IsNullOrEmpty(index.Name))
            {
                outputBuilder.Append(WrapFieldName(index.Name));
                outputBuilder.Append(" ");
            }

            outputBuilder.Append("PRIMARY KEY ");
        }
        else
        {
            switch (index.Mode)
            {
                case TableSchema.IndexMode.Unique:
                    outputBuilder.Append("UNIQUE ");
                    break;
                case TableSchema.IndexMode.FullText:
                    outputBuilder.Append("FULLTEXT ");
                    break;
                case TableSchema.IndexMode.Spatial:
                    outputBuilder.Append("SPATIAL ");
                    break;
            }

            outputBuilder.Append("INDEX ");

            if (!string.IsNullOrEmpty(index.Name))
            {
                outputBuilder.Append(WrapFieldName(index.Name));
                outputBuilder.Append(" ");
            }
        }

        if (index.Mode != TableSchema.IndexMode.Spatial)
        {
            switch (index.Type)
            {
                case TableSchema.IndexType.BTREE:
                    outputBuilder.Append(@"USING BTREE ");
                    break;
                case TableSchema.IndexType.RTREE:
                    outputBuilder.Append(@"USING RTREE ");
                    break;
                case TableSchema.IndexType.HASH:
                    outputBuilder.Append(@"USING HASH ");
                    break;
            }
        }

        outputBuilder.Append(@"(");
        for (int i = 0; i < index.Columns.Length; i++)
        {
            if (i > 0) outputBuilder.Append(",");

            var column = index.Columns[i];
            column.Target.Build(outputBuilder, conn, qry);
            if (column.Length != null) outputBuilder.AppendFormat("({0})", column.Length.Value);

            if (column.Sort != null)
                outputBuilder.Append(column.Sort == SortDirection.ASC ? " ASC" : " DESC");
        }
        outputBuilder.Append(@")");
    }

    public override void BuildColumnPropertiesDataType(
        TableSchema.Column column,
        out bool isDefaultAllowed,
        StringBuilder sb,
        ConnectorBase connection,
        Query relatedQuery)
    {
        isDefaultAllowed = true;

        if (column.LiteralType != null && column.LiteralType.Length > 0)
        {
            var dataType = column.ActualDataType;

            isDefaultAllowed = dataType != DataType.VarChar &&
                dataType != DataType.Char &&
                dataType != DataType.Text &&
                dataType != DataType.MediumText &&
                dataType != DataType.LongText &&
                column.Type == typeof(string);

            sb.Append(column.LiteralType);
            return;
        }

        var (dataTypeString, isDefaultAllowedResult) = BuildDataTypeDef(column.DataTypeDef);

        if (string.IsNullOrEmpty(dataTypeString))
        {
            throw new NotImplementedException("Unsupprted data type " + column.ActualDataType.ToString());
        }

        isDefaultAllowed = isDefaultAllowedResult;

        sb.Append(dataTypeString);

        if (column.AutoIncrement)
        {
            sb.Append(" AUTO_INCREMENT");
        }

        if (column.ComputedColumn != null)
        {
            sb.Append(" AS ");

            var parenthesis = column.ComputedColumn.Value.Value is IPhrase;
            if (parenthesis)
                sb.Append("(");
            sb.Append(column.ComputedColumn?.Build(connection, relatedQuery));
            if (parenthesis)
                sb.Append(")");

            if (column.ComputedColumnStored)
            {
                sb.Append(" STORED");
            }
        }

        if (!string.IsNullOrEmpty(column.Collate))
        {
            sb.Append(@" COLLATE ");
            sb.Append(column.Collate);
        }
    }

    public override (string typeString, bool isDefaultAllowed) BuildDataTypeDef(DataTypeDef typeDef, bool forCast = false)
    {
        string typeString = null;
        bool isDefaultAllowed = true;

        switch (typeDef.Type)
        {
            case DataType.VarChar:
                if (forCast)
                {
                    typeString = "CHAR";
                    break;
                }

                if (typeDef.MaxLength < 0)
                {
                    typeString = $"VARCHAR({VarCharMaxLength})";
                }
                else if (typeDef.MaxLength == 0)
                {
                    typeString = "TEXT";
                    isDefaultAllowed = false;
                }
                else if (typeDef.MaxLength <= VarCharMaxLength)
                {
                    typeString = $"VARCHAR({typeDef.MaxLength})";
                }
                else if (typeDef.MaxLength < 65536)
                {
                    typeString = "TEXT";
                    isDefaultAllowed = false;
                }
                else if (typeDef.MaxLength < 16777215)
                {
                    typeString = "MEDIUMTEXT";
                    isDefaultAllowed = false;
                }
                else
                {
                    typeString = "LONGTEXT";
                    isDefaultAllowed = false;
                }
                break;

            case DataType.Char:
                if (forCast)
                {
                    typeString = "CHAR";
                    break;
                }

                if (typeDef.MaxLength < 0)
                    typeString = $"CHAR({VarCharMaxLength})";
                else if (typeDef.MaxLength == 0 || typeDef.MaxLength >= VarCharMaxLength)
                    typeString = $"CHAR({VarCharMaxLength})";
                else
                    typeString = $"CHAR({typeDef.MaxLength})";
                break;

            case DataType.Text:
                if (forCast)
                {
                    typeString = "CHAR";
                    break;
                }

                typeString = "TEXT";
                isDefaultAllowed = false;
                break;

            case DataType.MediumText:
                if (forCast)
                {
                    typeString = "CHAR";
                    break;
                }

                typeString = "MEDIUMTEXT";
                isDefaultAllowed = false;
                break;

            case DataType.LongText:
                if (forCast)
                {
                    typeString = "CHAR";
                    break;
                }

                typeString = "LONGTEXT";
                isDefaultAllowed = false;
                break;

            case DataType.Boolean:
                if (forCast)
                {
                    typeString = "SIGNED";
                    break;
                }

                typeString = "BOOLEAN";
                break;

            case DataType.DateTime:
                typeString = typeDef.FractionalSecondsPrecision.HasValue
                    ? $"DATETIME({typeDef.FractionalSecondsPrecision.Value})"
                    : "DATETIME";
                break;

            case DataType.DateTimeOffset:
                typeString = typeDef.FractionalSecondsPrecision.HasValue
                    ? $"DATETIME({typeDef.FractionalSecondsPrecision.Value})"
                    : "DATETIME";
                break;

            case DataType.Date:
                typeString = "DATE";
                break;

            case DataType.Time:
                typeString = "TIME";
                break;

            case DataType.Numeric:
                if (forCast)
                {
                    typeString = typeDef.Precision > 0
                        ? $"DECIMAL({typeDef.Precision}, {typeDef.Scale})"
                        : "DECIMAL";
                    break;
                }

                if (typeDef.Precision > 0)
                {
                    typeString = $"NUMERIC({typeDef.Precision}, {typeDef.Scale})";
                }
                else
                {
                    typeString = "NUMERIC";
                }
                break;

            case DataType.Float:
                if (typeDef.Precision > 0 && IsBefore8_0_17() && !forCast)
                {
                    typeString = $"FLOAT({typeDef.Precision}, {typeDef.Scale})";
                }
                else
                {
                    typeString = "FLOAT";
                }
                break;

            case DataType.Double:
                if (typeDef.Precision > 0 && IsBefore8_0_17() && !forCast)
                {
                    typeString = $"DOUBLE({typeDef.Precision}, {typeDef.Scale})";
                }
                else
                {
                    typeString = "DOUBLE";
                }
                break;

            case DataType.Decimal:
                if (typeDef.Precision > 0)
                {
                    typeString = $"DECIMAL({typeDef.Precision}, {typeDef.Scale})";
                }
                else
                {
                    typeString = "DECIMAL";
                }
                break;

            case DataType.Money:
                if (typeDef.Precision > 0)
                {
                    typeString = $"DECIMAL({typeDef.Precision}, {typeDef.Scale})";
                }
                else
                {
                    typeString = "DECIMAL";
                }
                break;

            case DataType.TinyInt:
                if (forCast)
                {
                    typeString = "SIGNED";
                    break;
                }

                typeString = "TINYINT";
                break;

            case DataType.UnsignedTinyInt:
                if (forCast)
                {
                    typeString = "UNSIGNED";
                    break;
                }

                typeString = "TINYINT UNSIGNED";
                break;

            case DataType.SmallInt:
                if (forCast)
                {
                    typeString = "SIGNED";
                    break;
                }

                typeString = "SMALLINT";
                break;

            case DataType.UnsignedSmallInt:
                if (forCast)
                {
                    typeString = "UNSIGNED";
                    break;
                }

                typeString = "SMALLINT UNSIGNED";
                break;

            case DataType.Int:
                if (forCast)
                {
                    typeString = "SIGNED";
                    break;
                }

                typeString = "INT";
                break;

            case DataType.UnsignedInt:
                if (forCast)
                {
                    typeString = "UNSIGNED";
                    break;
                }

                typeString = "INT UNSIGNED";
                break;

            case DataType.BigInt:
                if (forCast)
                {
                    typeString = "SIGNED";
                    break;
                }

                typeString = "BIGINT";
                break;

            case DataType.UnsignedBigInt:
                if (forCast)
                {
                    typeString = "UNSIGNED";
                    break;
                }

                typeString = "BIGINT UNSIGNED";
                break;

            case DataType.Json:
                typeString = "JSON";
                break;

            case DataType.JsonBinary:
                typeString = "JSON";
                break;

            case DataType.Blob:
                typeString = "BLOB";
                break;

            case DataType.Binary:
                typeString = $"BINARY({VarCharMaxLength})";
                break;

            case DataType.VarBinary:
                typeString = $"VARBINARY({VarCharMaxLength})";
                break;

            case DataType.Guid:
                if (forCast)
                {
                    typeString = "CHAR";
                    break;
                }

                typeString = "CHAR(36)";
                break;

            case DataType.Geometry:
                typeString = "GEOMETRY";
                break;

            case DataType.GeometryCollection:
                typeString = "GEOMETRYCOLLECTION";
                break;

            case DataType.Point:
                typeString = "POINT";
                break;

            case DataType.LineString:
                typeString = "LINESTRING";
                break;

            case DataType.Polygon:
                typeString = "POLYGON";
                break;

            case DataType.Line:
                typeString = "LINE";
                break;

            case DataType.Curve:
                typeString = "CURVE";
                break;

            case DataType.Surface:
                typeString = "SURFACE";
                break;

            case DataType.LinearRing:
                typeString = "LINEARRING";
                break;

            case DataType.MultiPoint:
                typeString = "MULTIPOINT";
                break;

            case DataType.MultiLineString:
                typeString = "MULTILINESTRING";
                break;

            case DataType.MultiPolygon:
                typeString = "MULTIPOLYGON";
                break;

            case DataType.MultiCurve:
                typeString = "MULTICURVE";
                break;

            case DataType.MultiSurface:
                typeString = "MULTISURFACE";
                break;

            case DataType.Geographic:
                typeString = "GEOMETRY";
                break;

            case DataType.GeographicCollection:
                typeString = "GEOMETRYCOLLECTION";
                break;

            case DataType.GeographicPoint:
                typeString = "POINT";
                break;

            case DataType.GeographicLineString:
                typeString = "LINESTRING";
                break;

            case DataType.GeographicPolygon:
                typeString = "POLYGON";
                break;

            case DataType.GeographicLine:
                typeString = "LINE";
                break;

            case DataType.GeographicCurve:
                typeString = "CURVE";
                break;

            case DataType.GeographicSurface:
                typeString = "SURFACE";
                break;

            case DataType.GeographicLinearRing:
                typeString = "LINEARRING";
                break;

            case DataType.GeographicMultiPoint:
                typeString = "MULTIPOINT";
                break;

            case DataType.GeographicMultiLineString:
                typeString = "MULTILINESTRING";
                break;

            case DataType.GeographicMultiPolygon:
                typeString = "MULTIPOLYGON";
                break;

            case DataType.GeographicMultiCurve:
                typeString = "MULTICURVE";
                break;

            case DataType.GeographicMultiSurface:
                typeString = "MULTISURFACE";
                break;
        }

        if (!string.IsNullOrEmpty(typeDef.Charset))
        {
            typeString += $" CHARACTER SET {typeDef.Charset}";
        }

        return (typeString, isDefaultAllowed);
    }

    public override void BuildCollate(
        ValueWrapper value,
        string collation,
        SortDirection direction,
        StringBuilder sb,
        ConnectorBase connection,
        Query relatedQuery)
    {
        ValidateUnquotedIdentifier(collation, nameof(collation));

        sb.Append("(");
        value.Build(sb, connection, relatedQuery);
        sb.Append(" COLLATE ");
        sb.Append(collation);

        // COLLATE ASC/DESC not supported in MySQL

        sb.Append(")");
    }

    public override void BuildOrderByRandom(ValueWrapper? seedValue, ConnectorBase conn, StringBuilder outputBuilder)
    {
        outputBuilder.Append(@"RAND()");
    }

    public override void BuildRandWeight(
        Phrases.RandWeight phrase,
        StringBuilder sb,
        ConnectorBase conn,
        Query relatedQuery)
    {
        sb.Append("RAND() * ");
        sb.Append(phrase.Value.Build(conn, relatedQuery));
    }

    public override void BuildDateTimeAdd(
        Phrases.DateTimeAdd phrase,
        StringBuilder sb,
        ConnectorBase conn,
        Query relatedQuery)
    {
        sb.Append("TIMESTAMPADD(");
        sb.Append(phrase.Unit switch
        {
            Phrases.DateTimeUnit.Microsecond => "MICROSECOND",
            Phrases.DateTimeUnit.Millisecond => "MICROSECOND",
            Phrases.DateTimeUnit.Minute => "MINUTE",
            Phrases.DateTimeUnit.Hour => "HOUR",
            Phrases.DateTimeUnit.Day => "DAY",
            Phrases.DateTimeUnit.Week => "WEEK",
            Phrases.DateTimeUnit.Month => "MONTH",
            Phrases.DateTimeUnit.QuarterYear => "QUARTER",
            Phrases.DateTimeUnit.Year => "YEAR",
            _ => "SECOND",
        });
        sb.Append(',');
        sb.Append(phrase.Value2.Build(conn, relatedQuery));

        if (phrase.Unit == Phrases.DateTimeUnit.Millisecond)
            sb.Append(" * 1000");

        sb.Append(',');
        sb.Append(phrase.Value1.Build(conn, relatedQuery));
        sb.Append(')');
    }

    public override void BuildDateTimeDiff(
        Phrases.DateTimeDiff phrase,
        StringBuilder sb,
        ConnectorBase conn,
        Query relatedQuery)
    {
        sb.Append("TIMESTAMPDIFF(");
        sb.Append(phrase.Unit switch
        {
            Phrases.DateTimeUnit.Microsecond => "MICROSECOND",
            Phrases.DateTimeUnit.Millisecond => "MICROSECOND",
            Phrases.DateTimeUnit.Minute => "MINUTE",
            Phrases.DateTimeUnit.Hour => "HOUR",
            Phrases.DateTimeUnit.Day => "DAY",
            Phrases.DateTimeUnit.Week => "WEEK",
            Phrases.DateTimeUnit.Month => "MONTH",
            Phrases.DateTimeUnit.QuarterYear => "QUARTER",
            Phrases.DateTimeUnit.Year => "YEAR",
            _ => "SECOND",
        });
        sb.Append(',');
        sb.Append(phrase.Value1.Build(conn, relatedQuery));
        sb.Append(',');
        sb.Append(phrase.Value2.Build(conn, relatedQuery));
        sb.Append(')');

        if (phrase.Unit == Phrases.DateTimeUnit.Millisecond)
            sb.Append(" DIV 1000");
    }

    public override void BuildJsonArray(
        Phrases.JsonArray phrase,
        StringBuilder sb,
        ConnectorBase conn,
        Query relatedQuery)
    {
        EnsureJsonSupport("5.7.8", "JSON_ARRAY");
        sb.Append("JSON_ARRAY(");

        bool first = true;
        foreach (var value in phrase.Values)
        {
            if (first)
                first = false;
            else
                sb.Append(",");

            sb.Append(value.Build(conn, relatedQuery));
        }

        sb.Append(")");
    }

    public override void BuildJsonArrayInsert(
        Phrases.JsonArrayInsert phrase,
        StringBuilder sb,
        ConnectorBase conn,
        Query relatedQuery)
    {
        EnsureJsonSupport("5.7.8", "JSON_ARRAY_INSERT");
        sb.Append("JSON_ARRAY_INSERT(");
        sb.Append(phrase.Document.Build(conn, relatedQuery));

        foreach (var pair in phrase.Values)
        {
            sb.Append(", ");
            sb.Append(PrepareValue(pair.Path));
            sb.Append(", ");
            sb.Append(pair.Value.Build(conn, relatedQuery));
        }

        sb.Append(")");
    }

    public override void BuildJsonArrayAppend(
        Phrases.JsonArrayAppend phrase,
        StringBuilder sb,
        ConnectorBase conn,
        Query relatedQuery)
    {
        EnsureJsonSupport("5.7.9", "JSON_ARRAY_APPEND");
        sb.Append("JSON_ARRAY_APPEND(");
        sb.Append(phrase.Document.Build(conn, relatedQuery));

        for (int i = 0, len = phrase.Values.Count; i < len; i++)
        {
            sb.Append(", ");
            sb.Append(PrepareValue(phrase.Path));
            sb.Append(", ");
            sb.Append(phrase.Values[i].Build(conn, relatedQuery));
        }

        sb.Append(")");
    }

    public override void BuildJsonInsert(
        Phrases.JsonInsert phrase,
        StringBuilder sb,
        ConnectorBase conn,
        Query relatedQuery)
    {
        EnsureJsonSupport("5.7.8", "JSON_INSERT");
        sb.Append("JSON_INSERT(");
        sb.Append(phrase.Document.Build(conn, relatedQuery));

        foreach (var pair in phrase.Values)
        {
            sb.Append(", ");
            sb.Append(PrepareValue(pair.Path));
            sb.Append(", ");
            sb.Append(pair.Value.Build(conn, relatedQuery));
        }

        sb.Append(")");
    }

    public override void BuildJsonLength(
        Phrases.JsonLength phrase,
        StringBuilder sb,
        ConnectorBase conn,
        Query relatedQuery)
    {
        EnsureJsonSupport("5.7.8", "JSON_LENGTH");
        sb.Append("JSON_LENGTH(");
        sb.Append(phrase.Value.Build(conn, relatedQuery));
        sb.Append(")");
    }

    public override void BuildJsonObject(
        Phrases.JsonObject phrase,
        StringBuilder sb,
        ConnectorBase conn,
        Query relatedQuery)
    {
        EnsureJsonSupport("5.7.8", "JSON_OBJECT");
        sb.Append("JSON_OBJECT(");

        bool first = true;
        foreach (var pair in phrase.Values)
        {
            if (first)
                first = false;
            else
                sb.Append(",");

            sb.Append(pair.Key.Build(conn, relatedQuery));
            sb.Append(",");
            sb.Append(pair.Value.Build(conn, relatedQuery));
        }

        sb.Append(")");
    }

    public override void BuildJsonSet(
        Phrases.JsonSet phrase,
        StringBuilder sb,
        ConnectorBase conn,
        Query relatedQuery)
    {
        EnsureJsonSupport("5.7.8", "JSON_SET");
        sb.Append("JSON_SET(");
        sb.Append(phrase.Document.Build(conn, relatedQuery));

        foreach (var pair in phrase.Values)
        {
            sb.Append(", ");
            sb.Append(PrepareValue(pair.Path));
            sb.Append(", ");
            sb.Append(pair.Value.Build(conn, relatedQuery));
        }

        sb.Append(")");
    }

    public override void BuildJsonRemove(
        Phrases.JsonRemove phrase,
        StringBuilder sb,
        ConnectorBase conn,
        Query relatedQuery)
    {
        EnsureJsonSupport("5.7.8", "JSON_REMOVE");
        sb.Append("JSON_REMOVE(");
        sb.Append(phrase.Document.Build(conn, relatedQuery));

        foreach (var path in phrase.Paths)
        {
            sb.Append(", ");
            sb.Append(PrepareValue(path));
        }

        sb.Append(")");
    }

    public override void BuildJsonExtract(
        ValueWrapper value, JsonPathExpression path, bool unquote,
        StringBuilder sb, ConnectorBase conn, Query relatedQuery)
    {
        EnsureJsonSupport("5.7.8", "JSON_EXTRACT");
        var phrase = $"JSON_EXTRACT({value.Build(conn, relatedQuery)}, ";
        phrase += path.GetPath().Build(conn, relatedQuery);
        phrase += ")";

        if (unquote)
        {
            sb.Append(
                $"(CASE WHEN JSON_TYPE({phrase}) = 'NULL' THEN NULL" +
                $" WHEN JSON_TYPE({phrase}) = 'STRING' THEN JSON_UNQUOTE({phrase})" +
                $" ELSE {phrase} END)"
            );
        }
        else
        {
            sb.Append(phrase);
        }
    }

    public override void BuildJsonContains(
        ValueWrapper target, ValueWrapper candidate, JsonPathExpression path,
        StringBuilder sb, ConnectorBase conn, Query relatedQuery)
    {
        EnsureJsonSupport("5.7.8", "JSON_CONTAINS");
        sb.Append("JSON_CONTAINS(");
        target.Build(sb, conn, relatedQuery);
        sb.Append(", ");
        candidate.Build(sb, conn, relatedQuery);

        if (path != null && !path.IsEmpty())
        {
            sb.Append(", ");
            path.GetPath().Build(sb, conn, relatedQuery);
        }

        sb.Append(")");
    }

    public override void BuildMemberOfJsonArray(
        ValueWrapper value, ValueWrapper array,
        StringBuilder sb, ConnectorBase conn, Query relatedQuery)
    {
        EnsureJsonSupport("8.0.17", "MEMBER OF");
        sb.Append("(");

        value.Build(sb, conn, relatedQuery);

        sb.Append(" MEMBER OF(");
        array.Build(sb, conn, relatedQuery);
        sb.Append(")");

        sb.Append(")");
    }

    public override void BuildJsonExtractValue(
        ValueWrapper value, JsonPathExpression path,
        DataTypeDef returnType,
        Phrases.JsonValue.DefaultAction onEmptyAction, object onEmptyValue,
        Phrases.JsonValue.DefaultAction onErrorAction, object onErrorValue,
        StringBuilder sb, ConnectorBase conn, Query relatedQuery)
    {
        EnsureJsonSupport("5.7.8", "JSON_VALUE");
        if (!IsBefore8_0_21())
        {
            sb.Append("JSON_VALUE(");
            value.Build(sb, conn, relatedQuery);
            sb.Append($", {path.GetPath().Build(conn, relatedQuery)}");

            if (returnType != null)
            {
                var (typeString, _) = BuildDataTypeDef(returnType, true);
                if (typeString != null)
                {
                    sb.Append($" RETURNING {typeString}");
                }
            }

            if (onEmptyAction == Phrases.JsonValue.DefaultAction.Error)
                sb.Append($" ERROR ON EMPTY");
            else if (onEmptyValue == null)
                sb.Append($" NULL ON EMPTY");
            else sb.Append($" DEFAULT {PrepareValue(conn, onEmptyValue, relatedQuery)} ON EMPTY");

            if (onErrorAction == Phrases.JsonValue.DefaultAction.Error)
                sb.Append($" ERROR ON ERROR");
            else if (onErrorValue == null)
                sb.Append($" NULL ON ERROR");
            else sb.Append($" DEFAULT {PrepareValue(conn, onErrorValue, relatedQuery)} ON ERROR");

            sb.Append($")");
        }
        else
        {
            if (onEmptyAction == Phrases.JsonValue.DefaultAction.Error ||
                onErrorAction == Phrases.JsonValue.DefaultAction.Error ||
                onErrorValue != null)
            {
                throw new NotSupportedException(
                    "JSON_VALUE default actions require MySQL 8.0.21 or later");
            }

            var phrase = $"JSON_EXTRACT({value.Build(conn, relatedQuery)}, {path.GetPath().Build(conn, relatedQuery)})";

            if (returnType != null)
            {
                var (typeString, _) = BuildDataTypeDef(returnType, true);
                if (typeString != null)
                {
                    if (onEmptyValue != null && onEmptyAction == Phrases.JsonValue.DefaultAction.Value)
                    {
                        sb.Append(
                            $"(CASE WHEN {phrase} IS NULL THEN {PrepareValue(conn, onEmptyValue, relatedQuery)}" +
                            $" ELSE CAST(JSON_UNQUOTE({phrase}) AS {typeString}) END)"
                        );
                    }
                    else
                    {
                        sb.Append($"CAST(JSON_UNQUOTE({phrase}) AS {typeString})");
                    }
                    return;
                }
            }

            if (onEmptyValue != null && onEmptyAction == Phrases.JsonValue.DefaultAction.Value)
            {
                sb.Append(
                    $"(CASE WHEN {phrase} IS NULL THEN {PrepareValue(conn, onEmptyValue, relatedQuery)}" +
                    $" WHEN JSON_TYPE({phrase}) = 'NULL' THEN NULL" +
                    $" WHEN JSON_TYPE({phrase}) = 'STRING' THEN JSON_UNQUOTE({phrase})" +
                    $" ELSE {phrase} END)"
                );
            }
            else
            {
                sb.Append(
                    $"(CASE WHEN JSON_TYPE({phrase}) = 'NULL' THEN NULL" +
                    $" WHEN JSON_TYPE({phrase}) = 'STRING' THEN JSON_UNQUOTE({phrase})" +
                    $" ELSE {phrase} END)"
                );
            }
        }
    }

    public override void BuildJsonArrayAggregate(
        ValueWrapper value, bool isBinary,
        StringBuilder sb, ConnectorBase conn, Query relatedQuery)
    {
        EnsureJsonSupport("5.7.22", "JSON_ARRAYAGG");
        sb.Append("JSON_ARRAYAGG(");
        sb.Append(value.Build(conn, relatedQuery));
        sb.Append(")");
    }

    public override void BuildJsonObjectAggregate(
        ValueWrapper key, ValueWrapper value, bool isBinary,
        StringBuilder sb, ConnectorBase conn, Query relatedQuery)
    {
        EnsureJsonSupport("5.7.22", "JSON_OBJECTAGG");
        sb.Append("JSON_OBJECTAGG(");
        sb.Append(key.Build(conn, relatedQuery));
        sb.Append(",");
        sb.Append(value.Build(conn, relatedQuery));
        sb.Append(")");
    }

    public override string Aggregate_Some(string rawExpression)
    {
        return $"(SUM({rawExpression}) > 0)";
    }

    public override string Aggregate_Every(string rawExpression)
    {
        return $"(BIT_AND({rawExpression}) > 0)";
    }

    public override string GroupConcat(bool distinct, string rawExpression, string rawOrderBy, string separator)
    {
        var sb = new StringBuilder();

        sb.Append("GROUP_CONCAT(");

        if (distinct)
        {
            sb.Append("DISTINCT ");
        }

        sb.Append(rawExpression);

        if (rawOrderBy != null)
        {
            sb.Append(rawOrderBy);
        }

        if (separator != null)
        {
            sb.Append(" SEPARATOR " + PrepareValue(separator));
        }

        sb.Append(")");

        return sb.ToString();
    }

    public override void BuildChangeColumn(AlterTableQueryData alterData, StringBuilder sb, ConnectorBase conn, Query relatedQuery)
    {
        sb.Append(WrapFieldName(string.IsNullOrEmpty(alterData.OldItemName) ? alterData.Column.Name : alterData.OldItemName));
        sb.Append(" ");

        BuildColumnProperties(
            column: alterData.Column,
            noDefault: false,
            sb: sb,
            conn: conn,
            relatedQuery: relatedQuery);

        int idx = relatedQuery.Schema.Columns.IndexOf(alterData.Column);
        if (idx == 0) sb.Append(@"FIRST ");
        else if (!alterData.IgnoreColumnPosition) sb.AppendFormat(@"AFTER {0} ", WrapFieldName(relatedQuery.Schema.Columns[idx - 1].Name));
    }

    public override void BuildAddColumn(AlterTableQueryData alterData, StringBuilder sb, ConnectorBase conn, Query relatedQuery)
    {
        BuildColumnProperties(
            column: alterData.Column,
            noDefault: false,
            sb: sb,
            conn: conn,
            relatedQuery: relatedQuery);

        int idx = relatedQuery.Schema.Columns.IndexOf(alterData.Column);
        if (idx == 0) sb.Append(@"FIRST ");
        else if (!alterData.IgnoreColumnPosition) sb.AppendFormat(@"AFTER {0} ", WrapFieldName(relatedQuery.Schema.Columns[idx - 1].Name));
    }

    public override void BuildDropPrimaryKey(AlterTableQueryData alterData, StringBuilder sb, ConnectorBase conn, Query relatedQuery)
    {
        sb.Append($"DROP PRIMARY KEY");
    }
    
    public override string BuildFindString(
        ConnectorBase conn,
        ValueWrapper needle,
        ValueWrapper haystack,
        ValueWrapper? startAt,
        Query relatedQuery)
    {
        string ret = "LOCATE(";

        ret += needle.Build(conn, relatedQuery);
        ret += ",";
        ret += haystack.Build(conn, relatedQuery);

        if (startAt != null)
        {
            ret += ",";
            ret += startAt.Value.Build(conn, relatedQuery);
        }

        ret += ")";

        return ret;
    }

    public override void BuildIndexHints(
        IndexHintList hints,
        StringBuilder sb, ConnectorBase conn, Query relatedQuery)
    {
        foreach (var hint in hints)
        {
            switch (hint.Hint)
            {
                default:
                case IndexHintMode.Use:
                    sb.Append(" USE INDEX ");
                    break;

                case IndexHintMode.Ignore:
                    sb.Append(" IGNORE INDEX ");
                    break;

                case IndexHintMode.Force:
                    sb.Append(" FORCE INDEX ");
                    break;
            }

            sb.Append("(");
            var isFirst = true;
            foreach (var index in hint.IndexNames)
            {
                if (!isFirst) sb.Append(",");
                else isFirst = false;
                
                sb.Append(WrapFieldName(index));
            }
            sb.Append(")");
        }
    }

    #endregion

    #region Reading values from SQL

    public override Geometry ReadGeometry(object value)
    {
        byte[] geometryData = value as byte[];
        if (geometryData != null)
        {
            return WkbReader.GeometryFromWkb(geometryData, true);
        }
        return null;
    }

    #endregion

    #region Preparing values for SQL

    public override string WrapFieldName(string fieldName)
    {
        return '`' + fieldName.Replace("`", "``") + '`';
    }

    private static string CharactersNeedsBackslashes = // Other special characters for escaping
        "\u005c\u00a5\u0160\u20a9\u2216\ufe68\uff3c";
    private static string CharactersNeedsDoubling = // Kinds of quotes...
        "\u0027\u0060\u00b4\u02b9\u02ba\u02bb\u02bc\u02c8\u02ca\u02cb\u02d9\u0300\u0301\u2018\u2019\u201a\u2032\u2035\u275b\u275c\uff07";

    private static string EscapeStringWithBackslashes(string value)
    {
        var sb = new StringBuilder();
        foreach (char c in value)
        {
            if (CharactersNeedsDoubling.IndexOf(c) >= 0 || CharactersNeedsBackslashes.IndexOf(c) >= 0)
            {
                sb.Append("\\");
            }
            sb.Append(c);
        }
        return sb.ToString();
    }

    private static string EscapeStringWithoutBackslashes(string value)
    {
        var sb = new StringBuilder();
        foreach (char c in value)
        {
            if (CharactersNeedsDoubling.IndexOf(c) >= 0)
            {
                sb.Append(c);
            }
            else if (CharactersNeedsBackslashes.IndexOf(c) >= 0)
            {
                sb.Append("\\");
            }
            sb.Append(c);
        }
        return sb.ToString();
    }

    public override string EscapeString(string value)
    {
        if (_MySqlMode.NoBackSlashes)
        {
            return EscapeStringWithoutBackslashes(value);
        }
        else
        {
            return EscapeStringWithBackslashes(value);
        }
    }

    public override string PrepareValue(bool value)
    {
        return value ? "TRUE" : "FALSE";
    }

    public override string PrepareValue(Guid value)
    {
        return '\'' + value.ToString(@"D") + '\'';
    }

    public override string FormatBinary(byte[] value)
    {
        // Default to mysql syntax of representing binary literals as hex strings
        return $"UNHEX({StringUtils.ToHex(value)})";
    }

    public override string FormatDateTime(DateTime dateTime)
    {
        return FormatDateTimeWithFractionalSeconds(dateTime, 6);
    }

    public override string EscapeLike(string expression)
    {
        return expression.Replace("\x10", "\x10\x10").Replace("%", "\x10%").Replace("_", "\x10_");
    }

    public override string LikeEscapingStatement => "ESCAPE('\x10')";

    #endregion
}
