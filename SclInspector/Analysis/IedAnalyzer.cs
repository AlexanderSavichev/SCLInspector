using IEC61850.Common;
using SclInspector.Models;

namespace SclInspector.Analysis;

public class IedAnalyzer
{
    public List<ManufacturerSummary> SummarizeByManufacturer(IEnumerable<Ied> devices)
    {
        return devices.GroupBy(device => device.Manufacturer)
            .OrderBy(group => group.Key)
            .Select(group => new ManufacturerSummary (
                group.Key,
                group.Count(),
                group.Count(device => device.IsEnabled)
            ))
            .ToList();
    }

    public string ValidityDefiner(IedDataObject dataObject)
    {
        var resultList = new List<string>();
        var beh = dataObject.DataObjBehavior;

        string? modeRemark = beh switch
        {
            1 => null,
            2 => "function is blocked",
            3 => "test mode",
            4 => "test mode, outputs blocked",
            5 => "function is off",
            _ => $"unknown mode (Beh = {beh})"
        };
        if (modeRemark != null)
        {
            resultList.Add(modeRemark);
        }
        
        Validity validity = dataObject.DataObjQuality.Validity;
        string? validityCheck = validity switch
        {
            Validity.INVALID => $"Function is Invalid: {GetQualityReason(dataObject.DataObjQuality)}",
            Validity.QUESTIONABLE => $"Function is Questionable: {GetQualityReason(dataObject.DataObjQuality)}",
            _ => null
        };
        if (validityCheck != null)
        {
            resultList.Add(validityCheck);
        }

        if (dataObject.LocalTime.Year < 2000)
        {
            resultList.Add("Time is not set");
        }

        if (!dataObject.IsSyncronized)
        {
            resultList.Add("Valid, clock not synchronized");
        }

        if (resultList.Count > 0)
        {
            return String.Join(", ", resultList);
        }
       
        return "Valid";
    }
    
    private string GetQualityReason(Quality quality)
    {
        return quality switch
        {
            { Failure: true } => "Failure",
            { OldData: true } => "Old data",
            { Inconsistent: true } => "Inconsistent",
            { Inaccurate: true } => "Inaccurate",
            { OutOfRange: true } => "Out of range",
            { BadReference: true } => "Bad reference",
            { Oscillatory: true } => "Oscillatory",
            { Overflow: true } => "Overflow",
            { Substituted: true } => "Substituted",
            { Test: true } => "Test",
            { OperatorBlocked: true } => "Operator blocked",
            _ => quality.ToString()
        };
    }
}