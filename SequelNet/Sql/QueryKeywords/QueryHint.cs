namespace SequelNet;

public enum QueryHint
{
    None,

    /// <summary>
    /// Requests a locking read for rows that may be updated.
    /// Use inside a transaction to keep locks across subsequent statements.
    /// Supported in MySQL, PostgreSQL, and SQL Server.
    /// </summary>
    ForUpdate,

    /// <summary>
    /// Requests a shared locking read. The legacy MySQL name is retained for compatibility.
    /// Use inside a transaction to keep locks across subsequent statements.
    /// Supported in MySQL, PostgreSQL, and SQL Server.
    /// </summary>
    LockInShareMode,

    /// <summary>
    /// Requests a shared locking read using FOR SHARE where supported.
    /// </summary>
    ForShare
}
