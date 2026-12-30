using System.Text;
using DriveTree.Tests;

Console.OutputEncoding = Encoding.UTF8;

Action[] groups =
[
    ByteSizeTests.Run,
    ModelTests.Run,
    TreemapLayoutTests.Run,
    MftParserTests.Run,
    MftTreeAssemblerTests.Run,
    DirectoryScannerTests.Run,
    ReportExporterTests.Run,
    ScanServiceTests.Run
];

foreach (var group in groups)
    group();

return TestRunner.Finish();
