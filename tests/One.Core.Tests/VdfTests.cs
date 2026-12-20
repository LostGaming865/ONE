using One.Core.Detection;

namespace One.Core.Tests;

public class VdfTests
{
    [Fact]
    public void ParsesNestedLibraryFolders()
    {
        var text = """
        "libraryfolders"
        {
            "0"
            {
                "path"		"C:\\Program Files (x86)\\Steam"
                "apps" { "228980" "1" }
            }
            "1"
            {
                "path"		"D:\\SteamLibrary"
            }
        }
        """;
        var root = VdfNode.Parse(text);
        Assert.Equal(@"C:\Program Files (x86)\Steam", root["libraryfolders"]!["0"]!["path"]!.Value);
        Assert.Equal(@"D:\SteamLibrary", root["libraryfolders"]!["1"]!["path"]!.Value);
        Assert.Equal("1", root["libraryfolders"]!["0"]!["apps"]!["228980"]!.Value);
    }

    [Fact]
    public void IgnoresCommentsAndIsCaseInsensitive()
    {
        var root = VdfNode.Parse("// hi\n\"AppState\" { \"installdir\" \"assettocorsa\" }");
        Assert.Equal("assettocorsa", root["appstate"]!["INSTALLDIR"]!.Value);
    }
}
