namespace BuildingBlocks.Commands;

/// <summary>A write operation with a typed result (TECH_LEAD.md §5: every write is a command).</summary>
#pragma warning disable CA1040 // Marker interface: carries the result type for the dispatcher.
public interface ICommand<TResult>;
#pragma warning restore CA1040
