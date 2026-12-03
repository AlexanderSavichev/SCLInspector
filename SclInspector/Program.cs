using SclInspector.Models;
using SclInspector.Reporting;
using IEC61850.Client;
using SclInspector.Analysis;
using SclInspector.Online;
using SclInspector.Parsing;

if (args.Length < 2)
{
    PrintUsage();
    return 1;
}

Console.OutputEncoding = System.Text.Encoding.UTF8;
var reportWriter = new SclReportWriter();
var modelBrowser = new IedModelBrowser();
var nodes = new List<OnlineDataObject>();
var pathReport = "logical-nodes-report.txt";

var sclReader = new SclReader();
var groupParser = new GroupParser();
var settingsAnalyzer = new ProtectionSettingsAnalyzer();
var analyser = new IedAnalyzer();
var sclPath = args[0];
var iedName = args[1];

if (!File.Exists(sclPath))
{
    Console.WriteLine($"SCL file is not found at  {Path.GetFullPath(sclPath)}");
    return 1;
}

string host = args.ElementAtOrDefault(2) ?? "127.0.0.1";
string portText = args.ElementAtOrDefault(3) ?? "102";
var xml = File.ReadAllText(sclPath);

if (!PortParser.TryReadPort(portText, out var port))
{
    Console.WriteLine($"Port is not a valid port number: {portText} Need a number from 1 to 65535");
    return 1;
}

var logicalDeviceName = $"{iedName}PROT";

try
{
    using var connection = new IedConnection();

    connection.Connect(host, port);
    Console.WriteLine("Connected to the test IED");
    
    var groups = modelBrowser.CheckProtectionGroups(connection, logicalDeviceName);
    Console.WriteLine(groups);

    var logicalNodes = modelBrowser.ReadAllLogicalNodes(connection);
    var iedLogicalNodesWithDo = modelBrowser.ReadAllDataObjects(connection);
    var iedDataObjects = modelBrowser.ReadDataObjectsFromIed(connection, logicalDeviceName);
    var sclLogicalNodesWithDo = sclReader.FindExtendedDataObjectsInIed(xml, iedName);
    var sclNodesWithEquipment = sclReader.FindFunctionsForIed(xml, iedName);
    
    var nodeEquipmentReferenceDictionary = sclNodesWithEquipment
        .ToDictionary(
            node => node.NodeReference,
            node => node.PathToEquipment);
    
    Console.WriteLine("Logical nodes of the scl file are:");
    Console.WriteLine($"{"Logical node reference",-30} {"Data object name", -30} {"CDC", -10} {"Attributes", -40}");
    foreach (var node in sclLogicalNodesWithDo)
    {
        Console.WriteLine($"{node.LogicalNodeReference,-30} {node.Name, -30} {node.Cdc, -10} {node.Attributes, -40}");
    }
    
    Console.WriteLine("Logical nodes with equipment reference of the scl file are:");
    Console.WriteLine($"{"Path To Equipment",-30} {"Equipment Description", -30} {"Node Reference", -20} {"Functions Description", -50}");
    foreach (var node in sclNodesWithEquipment)
    {
        Console.WriteLine($"{node.PathToEquipment,-30} {node.EquipmentDescription, -30} {node.NodeReference, -20} {node.FunctionDescription, -50}");
    }

    Console.WriteLine("Logical nodes of the server are:");
    Console.WriteLine($"{"Logical device",-20} {"Node", -10} {"Prefix", 10} {"Class", -10} {"Inst", 10} {"Group", -25}");
    foreach (var node in logicalNodes)
    {
        var lnNames = LogicalNodeName.Parse(node.LogicalNodeName);
        var groupName = groupParser.NodeGroupDefiner(lnNames.LnClass);
        Console.WriteLine($"{node.LogicalDeviceName,-20} " +
                          $"{node.LogicalNodeName, -10} {lnNames.Prefix, 10} {lnNames.LnClass, -10} " +
                          $"{lnNames.Inst, 10} {groupName, -25}");
    }
    
    Console.WriteLine("Data objects of the server are:");
    Console.WriteLine($"{"Node Ref",-10} {"DO Behavior", -15} {"DO Name", -10} {"Has Value", -10} {"Validity", -15}" +
                      $" {"Is Outdated", -15} {"Is In Test", -15} {"Local Time", -25} {"Syncronized", -10}");
    foreach (var dataObject in iedDataObjects)
    {
        Console.WriteLine($"{dataObject.NodeReference,-10} {$"Beh={dataObject.DataObjBehavior}", -15} {dataObject.DataObjName, -10} " +
                          $"{dataObject.DataObjHasValue, -10} {dataObject.DataObjQuality.Validity, -15}" +
                          $" {dataObject.DataObjQuality.OldData, -15} {dataObject.DataObjQuality.Test, -15} {dataObject.LocalTime, -25} {dataObject.IsSyncronized, -10}");
    }
    
    Console.WriteLine("Data objects validation of the server are:");
    Console.WriteLine($"{"Node Ref",-10} {"DO Behavior", -15} {"DO Name", -10} {"Has Value", -10} {"Validity", -15}" +
                      $" {"Is Outdated", -30}");
    foreach (var dataObject in iedDataObjects)
    {
        Console.WriteLine($"{dataObject.NodeReference,-10} {$"Beh={dataObject.DataObjBehavior}", -15} {dataObject.DataObjName, -10} " +
                          $" {analyser.ValidityDefiner(dataObject), -30}");
    }

    for (int group = 1; group <= Math.Max(1, groups.NumberOfGroups); group++)
    {
        var protectionSetsFromScl = sclReader.ReadProtectionSettings(xml, iedName, group);
        foreach (var settings in protectionSetsFromScl)
        {
            Console.WriteLine($"SCL: {settings}");
        }
    
        var protectionSetsFromServer = modelBrowser.ReadProtectionSettingsFromIed(connection, logicalDeviceName, group);
        foreach (var settings in protectionSetsFromServer)
        {
            Console.WriteLine($"IED: {settings}");
        }

        var protectionComparassionList = settingsAnalyzer.Compare(protectionSetsFromScl, protectionSetsFromServer, 0.1);

        Console.WriteLine($"Group #{group}");
        Console.WriteLine($"{"Equipment Description",-15} {"LogicalNode Reference",-25} {"Parameter", -15} {"SclValue", 10} {"IedValue", 10} {"Unit", -30} {"Status", -15}");
        foreach (var settingComparison in protectionComparassionList)
        {
            var iedValue = settingComparison.IedValue?.ToString() ?? "-";
            var sclValue = settingComparison.SclValue?.ToString() ?? "-";
            var equipment = nodeEquipmentReferenceDictionary.GetValueOrDefault(settingComparison.LogicalNodeReference, "not bound");
            Console.WriteLine($"{equipment,-15} " +
                              $"{settingComparison.LogicalNodeReference,-25} " +
                              $"{settingComparison.Parameter, -15} {sclValue, 10} {iedValue, 10} " +
                              $"{settingComparison.Unit, -30} {settingComparison.Status, -15}");
        }
    }
    
    foreach (var node in iedLogicalNodesWithDo)
    {
        nodes.Add(node);
    }
}
catch (IedConnectionException ex)
{
    Console.WriteLine($"IEC 61850 error: {ex.Message}");
    Console.WriteLine($"Code: {ex.GetErrorCode()}, Error: {ex.GetIedClientError()}");
    return 1;
}
catch (InvalidDataException ex)               
{
    Console.WriteLine($"Data error: {ex.Message}");
    return 1;
}

reportWriter.Write(pathReport, nodes);

return 0;


static void PrintUsage()
{
    Console.WriteLine("Usage: SclInspector <SCD file> <IED name> [address] [port]");
    Console.WriteLine("SCD — substation project (SCL)");
    Console.WriteLine("IED name — name in <IED name=\"...\">, f.e. IED_T1");
    Console.WriteLine("address — terminal IP, by default 127.0.0.1");
    Console.WriteLine("port — TCP-port MMS, by default 102");
}