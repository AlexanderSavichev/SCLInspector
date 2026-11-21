namespace SclInspector.Models;

public record ProtectionSettings(
    string LogicalNodeReference,
    float? PickupSetting = null,
    long? OperateDelayMs = null,
    string? Units = null,
    float? MinVal = null,
    float? MaxVal = null, 
    float? StepSize = null
);