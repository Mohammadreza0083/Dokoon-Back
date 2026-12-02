namespace Dokoon.BuildingBlocks.Application;

/// <summary>
/// A command that does slow work outside the database (image processing, object storage, a provider call)
/// and saves its few rows itself at the end. The transaction behavior does not open a transaction for it,
/// so no pooled connection is held while that work runs. Use only when every write is one atomic save.
/// </summary>
public interface INonTransactionalCommand;
