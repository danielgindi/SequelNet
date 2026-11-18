using System;
using MySql.Data.MySqlClient;
using System.Globalization;
using System.Collections.Concurrent;
using System.Threading.Tasks;
using System.Threading;

[assembly: CLSCompliant(true)]

namespace SequelNet.Connector;

public class MySqlConnector : ConnectorBase
{
    public override DatabaseError GetDatabaseError(Exception exception)
    {
        if (exception is not MySql.Data.MySqlClient.MySqlException mySqlException)
            return DatabaseError.Unknown;

        return mySqlException.Number switch
        {
            1062 => DatabaseError.UniqueViolation,
            1452 => DatabaseError.ForeignKeyViolation,
            1091 => DatabaseError.UndefinedObject,
            1060 => DatabaseError.DuplicateColumn,
            1050 => DatabaseError.DuplicateTable,
            1054 => DatabaseError.UndefinedColumn,
            1061 => DatabaseError.DuplicateIndex,
            1205 or 3572 => DatabaseError.LockNotAvailable,
            1213 => DatabaseError.Deadlock,
            _ => DatabaseError.Unknown
        };
    }

    #region Instancing

    private MySqlFactory _Factory;

    public override SqlServiceType TYPE
    {
        get { return SqlServiceType.MYSQL; }
    }

#pragma warning disable CS3002 // Return type is not CLS-compliant
    public static MySqlConnection CreateSqlConnection(string connectionString)
#pragma warning restore CS3002 // Return type is not CLS-compliant
    {
        return new MySqlConnection(connectionString);
    }

    public MySqlConnector(MySqlFactory factory)
    {
        _Factory = factory;
        Connection = CreateSqlConnection(_Factory.ConnectionString);
    }

    public MySqlConnector(string connectionString)
    {
        _Factory = MySqlFactory.Shared;
        Connection = CreateSqlConnection(connectionString);
    }

    ~MySqlConnector()
    {
        Dispose(false);
    }

    public override IConnectorFactory Factory => _Factory;

    private static ConcurrentDictionary<MySqlMode, MySqlLanguageFactory> _LanguageFactories = new ConcurrentDictionary<MySqlMode, MySqlLanguageFactory>();
    private MySqlLanguageFactory _LanguageFactory = null;
    private MySqlMode? _LanguageMode = null;

    public override LanguageFactory Language
    {
        get
        {
            var sqlMode = GetMySqlMode();
            if (_LanguageFactory == null || _LanguageMode != sqlMode)
            {
                if (!sqlMode.IsVersionKnown || !_LanguageFactories.TryGetValue(sqlMode, out var factory))
                {
                    factory = new MySqlLanguageFactory(sqlMode);

                    if (sqlMode.IsVersionKnown)
                        _LanguageFactories[sqlMode] = factory;
                }

                _LanguageFactory = factory;
                _LanguageMode = sqlMode;
            }

            return _LanguageFactory;
        }
    }

    #endregion

    #region Executing

    public override int ExecuteScript(string querySql)
    {
        if (Connection.State == System.Data.ConnectionState.Closed) 
            Connection.Open();

        MySqlScript script = new MySqlScript((MySqlConnection)Connection, querySql);
        return script.Execute();
    }

    public override async Task<int> ExecuteScriptAsync(string querySql, CancellationToken? cancellationToken = null)
    {
        if (Connection.State == System.Data.ConnectionState.Closed)
            await Connection.OpenAsync();

        MySqlScript script = new MySqlScript((MySqlConnection)Connection, querySql);
        return await script.ExecuteAsync(cancellationToken ?? CancellationToken.None);
    }

    #endregion

    #region Utilities

    static private ConcurrentDictionary<string, MySqlMode> _Map_ConnStr_SqlMode = new ConcurrentDictionary<string, MySqlMode>();

    private MySqlMode? _MySqlMode = null;

    public MySqlMode GetMySqlMode()
    {
        if (_MySqlMode == null || !_MySqlMode.Value.IsVersionKnown)
        {
            if (_Map_ConnStr_SqlMode.TryGetValue(Connection.ConnectionString, out var sqlMode))
            {
                _MySqlMode = sqlMode;
            }
            else
            {
                // Connection string may be altered after connection is opened (persisting without passwords etc.)
                if (Connection.State == System.Data.ConnectionState.Closed)
                {
                    Connection.Open(); // Open to get ConnectionString to change to its secure form

                    if (_Map_ConnStr_SqlMode.TryGetValue(Connection.ConnectionString, out sqlMode))
                        _MySqlMode = sqlMode;
                }

                if (_MySqlMode == null || !_MySqlMode.Value.IsVersionKnown)
                {
                    sqlMode = _MySqlMode ?? new MySqlMode();

                    try
                    {
                        sqlMode.SqlMode = ExecuteScalar("SELECT @@SQL_MODE").ToString();
                    }
                    catch { }

                    try
                    {
                        sqlMode.Version = ExecuteScalar("SELECT @@VERSION").ToString();
                    }
                    catch { }

                    // Retry unknown versions on a later call instead of sharing the failure.
                    if (sqlMode.IsVersionKnown)
                        _Map_ConnStr_SqlMode[Connection.ConnectionString] = sqlMode;

                    _MySqlMode = sqlMode;
                }
            }
        }

        return _MySqlMode.Value;
    }

    public override string GetVersion()
    {
        return GetMySqlMode().Version;
    }

    public override bool SupportsSelectPaging()
    {
        return true;
    }

#pragma warning disable CS3002 // Return type is not CLS-compliant
    public MySqlConnection GetUnderlyingConnection()
#pragma warning restore CS3002 // Return type is not CLS-compliant
    {
        return (MySqlConnection)Connection;
    }

    public override object GetLastInsertID()
    {
        return ExecuteScalar(@"SELECT LAST_INSERT_ID() AS id");
    }

    public override Task<object> GetLastInsertIdAsync()
    {
        return ExecuteScalarAsync(@"SELECT LAST_INSERT_ID() AS id");
    }

    public override void SetIdentityInsert(string tableName, bool enabled)
    {
        // Nothing to do. In MySql IDENTITY_INSERT is always allowed
    }

    public override bool CheckIfTableExists(string tableName)
    {
        return ExecuteScalar(@"SHOW TABLES LIKE " + Language.PrepareValue(tableName)) != null;
    }

    public override async Task<bool> CheckIfTableExistsAsync(string tableName)
    {
        return await ExecuteScalarAsync(@"SHOW TABLES LIKE " + Language.PrepareValue(tableName)) != null;
    }

    #endregion

    #region DB Mutex

    public override bool GetLock(string lockName, TimeSpan timeout, SqlMutexOwner owner = SqlMutexOwner.Session, string dbPrincipal = null)
    {
        object sqlLock = ExecuteScalar(
            string.Format("SELECT GET_LOCK({0}, {1})",
            Language.PrepareValue(lockName), 
            (timeout == TimeSpan.MaxValue ? "-1" : timeout.TotalSeconds.ToString(CultureInfo.InvariantCulture))));

        if (sqlLock == null || 
            sqlLock == DBNull.Value || 
            (sqlLock is System.Data.SqlTypes.INullable && ((System.Data.SqlTypes.INullable)sqlLock).IsNull) ||
            Convert.ToInt32(sqlLock) != 1)
        {
            return false;
        }

        return true;
    }

    public override bool IsLockUsed(string lockName, SqlMutexOwner owner = SqlMutexOwner.Session, string dbPrincipal = null)
    {
        object sqlLock = ExecuteScalar($"SELECT IS_USED_LOCK({Language.PrepareValue(lockName)})");

        if (sqlLock == null ||
            sqlLock == DBNull.Value ||
            (sqlLock is System.Data.SqlTypes.INullable && ((System.Data.SqlTypes.INullable)sqlLock).IsNull) ||
            Convert.ToInt32(sqlLock) != 1)
        {
            return false;
        }

        return true;
    }

    public override bool IsLockFree(string lockName, SqlMutexOwner owner = SqlMutexOwner.Session, string dbPrincipal = null)
    {
        object sqlLock = ExecuteScalar($"SELECT IS_FREE_LOCK({Language.PrepareValue(lockName)})");

        if (sqlLock == null ||
            sqlLock == DBNull.Value ||
            (sqlLock is System.Data.SqlTypes.INullable && ((System.Data.SqlTypes.INullable)sqlLock).IsNull) ||
            Convert.ToInt32(sqlLock) != 1)
        {
            return false;
        }

        return true;
    }

    public override bool ReleaseLock(string lockName, SqlMutexOwner owner = SqlMutexOwner.Session, string dbPrincipal = null)
    {
        object sqlLock = ExecuteScalar($"SELECT RELEASE_LOCK({Language.PrepareValue(lockName)})");
        if (sqlLock == null ||
            sqlLock == DBNull.Value ||
            (sqlLock is System.Data.SqlTypes.INullable && ((System.Data.SqlTypes.INullable)sqlLock).IsNull) ||
            Convert.ToInt32(sqlLock) != 1)
        {
            return false;
        }

        return true;
    }

    #endregion
}
