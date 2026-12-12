namespace Fdd.Core.Domain;

/// <summary>
/// Optimistic concurrency with a plain number, because SQLite has no rowversion type.
/// The DbContext increments <see cref="Version"/> on every update, and a save from stale data is refused.
/// </summary>
public interface IVersioned
{
    long Version { get; }
}
