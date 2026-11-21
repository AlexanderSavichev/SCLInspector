namespace SclInspector.Models;

public record SclDataObject(
    string LogicalNodeReference, 
    string Name, 
    string Cdc, 
    string Attributes);