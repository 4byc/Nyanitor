namespace PCHealth.Core;

/// <summary>
/// One box on the Hardware page. Kind: cpu, board, memory, gpu, disk, network, os.
/// Key links the box to its live sensors (SensorReading.Component) and its detail page.
/// </summary>
public record HwComponent(string Key, string Kind, string Title, string Headline, List<string> Summary, List<Row> Specs, Level? Status = null);
