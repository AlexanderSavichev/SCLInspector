namespace SclInspector.Models;

public record EquipmentIEDReference(
    
    string PathToEquipment,
    
    string? EquipmentDescription,
    
    string NodeReference,
    
    string? FunctionDescription = null
);