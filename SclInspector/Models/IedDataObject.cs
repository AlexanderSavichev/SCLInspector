using IEC61850.Common;

namespace SclInspector.Models;

public record IedDataObject(
    
    string NodeReference,
    
    long DataObjBehavior,
    
    string DataObjName,
    
    bool DataObjHasValue,
    
    Quality DataObjQuality,
    
    DateTime LocalTime,
    
    bool IsSyncronized
);