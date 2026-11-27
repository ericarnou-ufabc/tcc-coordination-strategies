namespace Fines.Application.Pipeline;

/// <summary>The six steps of the pipeline, numbered as in TECH_LEAD.md §3.</summary>
public enum PipelineStep
{
    Capture = 1,
    VehicleIdentification = 2,
    DriverIdentification = 3,
    Classification = 4,
    DeadlineCheck = 5,
    Routing = 6,
}
