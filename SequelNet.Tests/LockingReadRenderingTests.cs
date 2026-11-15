using SequelNet;
using SequelNet.Connector;

namespace Tests;

public class LockingReadRenderingTests
{
    [TestCase(LockWaitMode.Wait, " FOR UPDATE")]
    [TestCase(LockWaitMode.NoWait, " FOR UPDATE NOWAIT")]
    [TestCase(LockWaitMode.SkipLocked, " FOR UPDATE SKIP LOCKED")]
    public void MySql_RendersUpdateLocksWithBothProviders(LockWaitMode waitMode, string suffix)
    {
        foreach (var language in new LanguageFactory[]
        {
            new MySqlLanguageFactory(new MySqlMode { Version = "8.0.21" }),
            new MySql2LanguageFactory(new MySql2Mode { Version = "8.0.21" })
        })
        {
            var query = new Query("jobs").SelectAll().Hint(QueryHint.ForUpdate, waitMode);
            var sql = query.BuildCommand(new TestConnector(ConnectorBase.SqlServiceType.MYSQL, language));

            Assert.That(sql, Is.EqualTo(" SELECT * FROM `jobs`" + suffix));
        }
    }

    [TestCase(QueryHint.ForShare, LockWaitMode.Wait, " FOR SHARE")]
    [TestCase(QueryHint.ForShare, LockWaitMode.NoWait, " FOR SHARE NOWAIT")]
    [TestCase(QueryHint.ForShare, LockWaitMode.SkipLocked, " FOR SHARE SKIP LOCKED")]
    [TestCase(QueryHint.LockInShareMode, LockWaitMode.NoWait, " FOR SHARE NOWAIT")]
    [TestCase(QueryHint.LockInShareMode, LockWaitMode.SkipLocked, " FOR SHARE SKIP LOCKED")]
    public void MySql_RendersSharedLocks(QueryHint lockHint, LockWaitMode waitMode, string suffix)
    {
        var query = new Query("jobs").SelectAll().Hint(lockHint, waitMode);
        var connector = new TestConnector(
            ConnectorBase.SqlServiceType.MYSQL,
            new MySqlLanguageFactory(new MySqlMode { Version = "8.0.21" }));

        Assert.That(query.BuildCommand(connector), Is.EqualTo(" SELECT * FROM `jobs`" + suffix));
    }

    [Test]
    public void LegacyHint_UsesDefaultWaitBehavior()
    {
        var query = new Query("jobs").SelectAll().Hint(QueryHint.LockInShareMode);
        var connector = new TestConnector(
            ConnectorBase.SqlServiceType.MYSQL,
            new MySqlLanguageFactory(new MySqlMode { Version = "8.0.21" }));

        Assert.That(query.BuildCommand(connector), Is.EqualTo(" SELECT * FROM `jobs` LOCK IN SHARE MODE"));
    }

    [TestCase(LockWaitMode.Wait, " FOR SHARE")]
    [TestCase(LockWaitMode.NoWait, " FOR SHARE NOWAIT")]
    [TestCase(LockWaitMode.SkipLocked, " FOR SHARE SKIP LOCKED")]
    public void PostgreSql_RendersSharedLocks(LockWaitMode waitMode, string suffix)
    {
        var query = new Query("jobs").SelectAll().Hint(QueryHint.ForShare, waitMode);
        var connector = new TestConnector(
            ConnectorBase.SqlServiceType.POSTGRESQL,
            new PostgreSQLLanguageFactory(new PostgreSQLMode { Version = "16.0" }));

        Assert.That(query.BuildCommand(connector), Is.EqualTo(" SELECT * FROM \"jobs\"" + suffix));
    }

    [TestCase(QueryHint.ForUpdate, LockWaitMode.Wait, "UPDLOCK")]
    [TestCase(QueryHint.ForUpdate, LockWaitMode.NoWait, "UPDLOCK,NOWAIT")]
    [TestCase(QueryHint.ForUpdate, LockWaitMode.SkipLocked, "UPDLOCK,READPAST")]
    [TestCase(QueryHint.ForShare, LockWaitMode.NoWait, "REPEATABLEREAD,NOWAIT")]
    public void SqlServer_RendersTableHintsWithIndexHint(
        QueryHint lockHint,
        LockWaitMode waitMode,
        string hints)
    {
        var query = new Query("jobs")
            .SelectAll()
            .IndexHint("ix_jobs", IndexHintMode.Force)
            .Hint(lockHint, waitMode);
        var connector = new TestConnector(
            ConnectorBase.SqlServiceType.MSSQL,
            new MsSqlLanguageFactory(new MsSqlVersion { Version = "16.0" }));

        Assert.That(query.BuildCommand(connector),
            Is.EqualTo(" SELECT * FROM [jobs] WITH(" + hints + ",INDEX([ix_jobs]))"));
    }

    [Test]
    public void MySql_RejectsNewLockSyntaxOnOldServers()
    {
        foreach (var language in new LanguageFactory[]
        {
            new MySqlLanguageFactory(new MySqlMode { Version = "5.7.44" }),
            new MySql2LanguageFactory(new MySql2Mode { Version = "5.7.44" })
        })
        {
            var query = new Query("jobs").SelectAll().Hint(QueryHint.ForUpdate, LockWaitMode.NoWait);
            var connector = new TestConnector(ConnectorBase.SqlServiceType.MYSQL, language);

            Assert.Throws<NotSupportedException>((Action)(() => query.BuildCommand(connector)));

            var shareQuery = new Query("jobs").SelectAll().Hint(QueryHint.ForShare);
            Assert.Throws<NotSupportedException>((Action)(() => shareQuery.BuildCommand(connector)));
        }
    }

    [Test]
    public void LockingRead_RejectsMissingLockAndUnsupportedDatabase()
    {
        var query = new Query("jobs").SelectAll().Hint(QueryHint.ForUpdate, LockWaitMode.NoWait);
        var connector = new TestConnector(ConnectorBase.SqlServiceType.MSACCESS, new OleDbLanguageFactory());

        using (Assert.EnterMultipleScope())
        {
            Assert.Throws<ArgumentException>((Action)(() =>
                new Query("jobs").Hint(QueryHint.None, LockWaitMode.NoWait)));
            Assert.Throws<NotSupportedException>((Action)(() => query.BuildCommand(connector)));
        }
    }

    private sealed class TestConnector : ConnectorBase
    {
        private readonly SqlServiceType _type;
        private readonly LanguageFactory _language;

        public TestConnector(SqlServiceType type, LanguageFactory language)
        {
            _type = type;
            _language = language;
        }

        public override SqlServiceType TYPE => _type;
        public override IConnectorFactory Factory => throw new NotSupportedException();
        public override LanguageFactory Language => _language;
        public override int ExecuteScript(string querySql) => throw new NotSupportedException();
        public override Task<int> ExecuteScriptAsync(
            string querySql,
            CancellationToken? cancellationToken = null) => throw new NotSupportedException();
        public override object GetLastInsertID() => throw new NotSupportedException();
        public override Task<object> GetLastInsertIdAsync() => throw new NotSupportedException();
        public override bool CheckIfTableExists(string tableName) => throw new NotSupportedException();
        public override Task<bool> CheckIfTableExistsAsync(string tableName) => throw new NotSupportedException();
    }
}
