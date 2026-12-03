using IEC61850.Client;
using IEC61850.Common;
using SclInspector.Models;

namespace SclInspector.Online;

public class IedModelBrowser
{
    public List<OnlineDataObject> ReadAllDataObjects(IedConnection connection)
    {
        var resultList = new List<OnlineDataObject>();
        var logicalDevices = connection.GetServerDirectory();
        foreach (var logicalDevice in logicalDevices)
        {
            var logicalNodes = connection.GetLogicalDeviceDirectory(logicalDevice)
                .Select(node => new OnlineLogicalNode(logicalDevice, node));
            foreach (var node in logicalNodes)
            {
                resultList.AddRange(ReadDataObjects(connection, node));
            }
        }
        return resultList;
    }
    
    private List<OnlineDataObject> ReadDataObjects(IedConnection connection, OnlineLogicalNode node)
    {
        var resultList = new List<OnlineDataObject>();
        var nodePath = $"{node.LogicalDeviceName}/{node.LogicalNodeName}";
        var dataObjects = connection.GetLogicalNodeDirectory(nodePath, ACSIClass.ACSI_CLASS_DATA_OBJECT)
            .Select(dataObj => new OnlineDataObject(node.LogicalDeviceName, node.LogicalNodeName, dataObj));
        resultList.AddRange(dataObjects);
        return resultList;
    }

    public List<OnlineLogicalNode> ReadAllLogicalNodes(IedConnection connection)
    {
        var resultList = new List<OnlineLogicalNode>();
        var logicalDevices = connection.GetServerDirectory();
        foreach (var logicalDevice in logicalDevices)
        {
            resultList.AddRange(connection.GetLogicalDeviceDirectory(logicalDevice)
                .Select(node => new OnlineLogicalNode(logicalDevice, node)));
        }
        return resultList;
    }

    public List<ProtectionSettings> ReadProtectionSettingsFromIed(IedConnection connection, string iedName, int? settingsGroup)
    {
        var resultList = new List<ProtectionSettings>();
        var groupParser = new GroupParser();
        var logicalDevices = connection.GetServerDirectory();
        foreach (var device in logicalDevices)
        {
            if (device.Equals(iedName))
            {
                var logicalNodes = connection.GetLogicalDeviceDirectory(device)
                    .Select(node => new OnlineLogicalNode(device, node));
                foreach (var node in logicalNodes)
                {
                    var lnName = LogicalNodeName.Parse(node.LogicalNodeName);
                    var groupName = groupParser.NodeGroupDefiner(lnName.LnClass);
                    var dataObjInNode = connection.GetLogicalNodeDirectory($"{iedName}/{lnName.Name}", ACSIClass.ACSI_CLASS_DATA_OBJECT);
                    var isStrVal = dataObjInNode.Contains("StrVal");
                    if (groupName == LogicalNodeGroup.Protection && isStrVal)
                    {
                        resultList.Add(ReadSingleProtectionSettings(connection, node.Reference, iedName, settingsGroup?? 1));
                    }
                }
            }
        }
        return resultList;
    }

    public ProtectionGroups CheckProtectionGroups(IedConnection connection, string reference)
    {
        var controlBlocks = connection.GetLogicalNodeDirectory($"{reference}/LLN0", ACSIClass.ACSI_CLASS_SGCB);

        if (controlBlocks.Count == 0)
        {
            return new ProtectionGroups(0, 0);
        }

        uint numberOfGroups = connection.ReadValue($"{reference}/LLN0.SGCB.NumOfSG", FunctionalConstraint.SP).ToUint32();
        uint activeGroup = connection.ReadValue($"{reference}/LLN0.SGCB.ActSG", FunctionalConstraint.SP).ToUint32();

        return new ProtectionGroups((int)numberOfGroups, activeGroup);
    }

    public List<IedDataObject> ReadDataObjectsFromIed(IedConnection connection, string iedName)
    {
        var resultList = new List<IedDataObject>();
        var groupParser = new GroupParser();
        var logicalDevices = connection.GetServerDirectory();
        foreach (var device in logicalDevices)
        {
            if (device.Equals(iedName))
            {
                var logicalNodes = connection.GetLogicalDeviceDirectory(device)
                    .Where(node =>
                    { 
                        var lnName = LogicalNodeName.Parse(node);
                        return groupParser.NodeGroupDefiner(lnName.LnClass) == LogicalNodeGroup.Protection;
                    })
                    .Select(node => new OnlineLogicalNode(device, node));
                foreach (var node in logicalNodes)
                {
                    var lnName = LogicalNodeName.Parse(node.LogicalNodeName);
                    var dataObjInNode = connection.GetLogicalNodeDirectory($"{iedName}/{lnName.Name}", ACSIClass.ACSI_CLASS_DATA_OBJECT);
                    long? beh = null;
                    if (dataObjInNode.Contains("Beh"))
                    {
                        beh = connection.ReadIntegerValue($"{iedName}/{lnName.Name}.Beh.stVal", FunctionalConstraint.ST);
                    }

                    foreach (var dataObj in dataObjInNode)
                    {
                        if (dataObj == "Str" || dataObj == "Op" || dataObj == "Tr")
                        {
                            bool value = connection.ReadBooleanValue($"{iedName}/{lnName.Name}.{dataObj}.general", FunctionalConstraint.ST);
                            string reference = $"{iedName}/{lnName.Name}.{dataObj}";
                            Quality quality = connection.ReadQualityValue($"{reference}.q", FunctionalConstraint.ST);
                            Timestamp time = connection.ReadTimestampValue($"{reference}.t", FunctionalConstraint.ST);
                            resultList.Add(new IedDataObject(lnName.Name, 
                                beh ?? 0, 
                                dataObj, 
                                value, 
                                quality, 
                                time.AsDateTime().ToLocalTime(),
                                !time.ClockNotSynchronized));
                        }
                    }
                }
            }
        }
        return resultList;
        
    }
      private ProtectionSettings ReadSingleProtectionSettings(IedConnection connection, string logicalNodeReference, string iedName, int settingsGroup)
    {
        var groups = CheckProtectionGroups(connection, iedName);

        var functionalConstraint = FunctionalConstraint.SP;

        var strValConstraints = connection.GetDataDirectoryFC($"{logicalNodeReference}.StrVal");
        var isSetMagSg = strValConstraints.Contains("setMag[SG]");

        if (groups.NumberOfGroups > 0 && groups.ActiveGroup == settingsGroup && isSetMagSg)
        {
            functionalConstraint = FunctionalConstraint.SG;
        }
        else if (groups.NumberOfGroups > 0 && groups.ActiveGroup != settingsGroup && isSetMagSg)
        {
            functionalConstraint = FunctionalConstraint.SE;
            connection.WriteValue($"{iedName}/LLN0.SGCB.EditSG", FunctionalConstraint.SP, new MmsValue((uint)settingsGroup)); 
        }
        
        var reference = $"{logicalNodeReference}.StrVal";
        var strValAttributes = connection.GetDataDirectory(reference);
        var strVal = connection.ReadFloatValue($"{reference}.setMag.f", functionalConstraint);
        string? resultUnitText = null;
        var unitsCodes = new Dictionary<long, string>
        {
            [1] = "No unit", [4] = "s", [5] = "A", [29] = "V", [33] = "Hz"
        };
        var multiplierCodes = new Dictionary<long, string>
        {
            [-3] = "m", [0] = "", [3] = "k", [6] = "M"
        };
        if (strValAttributes.Contains("units"))
        {
            var units = connection.ReadIntegerValue($"{reference}.units.SIUnit", FunctionalConstraint.CF);
            var multiplier = connection.ReadIntegerValue($"{reference}.units.multiplier", FunctionalConstraint.CF);
            string multiplierText = multiplierCodes.GetValueOrDefault(multiplier) ?? "";
            string unitText = unitsCodes.GetValueOrDefault(units) ?? $"Unknown code {units}";
            resultUnitText = multiplierText + unitText;
        }
        
        float? minVal = null;
        if (strValAttributes.Contains("minVal"))
        {
            minVal = connection.ReadFloatValue($"{reference}.minVal.f", FunctionalConstraint.CF);
        }
        float? maxVal = null;
        if (strValAttributes.Contains("maxVal"))
        {
            maxVal = connection.ReadFloatValue($"{reference}.maxVal.f", FunctionalConstraint.CF);
        }
        float? stepSize = null;
        if (strValAttributes.Contains("stepSize"))
        {
            stepSize = connection.ReadFloatValue($"{reference}.stepSize.f", FunctionalConstraint.CF);
        }
        
        long tripVal = connection.ReadIntegerValue($"{logicalNodeReference}.OpDlTmms.setVal", functionalConstraint);

        if (groups.NumberOfGroups > 0 && groups.ActiveGroup != settingsGroup)
        {
            connection.WriteValue($"{iedName}/LLN0.SGCB.EditSG", FunctionalConstraint.SP, new MmsValue((uint)0)); 
        }
        
        return new ProtectionSettings(logicalNodeReference, strVal, tripVal, resultUnitText, minVal, maxVal, stepSize);
    }
}