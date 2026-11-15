namespace SequelNet;

/// <summary>
/// Controls what a locking read does when another transaction holds a row lock.
/// </summary>
public enum LockWaitMode
{
    /// <summary>Wait for a conflicting lock to be released.</summary>
    Wait,

    /// <summary>Fail immediately when a requested lock cannot be acquired.</summary>
    NoWait,

    /// <summary>
    /// Omit locked rows. SQL Server READPAST can still wait on page locks and has isolation-level restrictions.
    /// </summary>
    SkipLocked
}
