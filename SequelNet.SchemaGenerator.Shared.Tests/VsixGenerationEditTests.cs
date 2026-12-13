using SequelNet.SchemaGenerator.VSIX;
using Xunit;

namespace SequelNet.SchemaGenerator.Shared.Tests;

public class VsixGenerationEditTests
{
    private static readonly string DocumentPath = Path.Combine(
        Path.GetTempPath(), "SequelNetVsixTests", "Records.cs");

    [Theory]
    [InlineData("\n")]
    [InlineData("\r\n")]
    public async Task CreateAsync_Preserves_Unicode_And_Source_Outside_The_Generated_Region(string newline)
    {
        var prefix = "// Hand-written שלום 😀" + newline;
        var macro = Macro("MyRecord", newline);
        var suffix = newline + "public partial class MyRecord { public string Custom => \"שלום 😀\"; }" + newline;
        var document = prefix + macro + suffix;

        var edit = await CreateAsync(document, caretOffset: prefix.Length + 3);
        var updated = Apply(document, edit);

        Assert.Equal(prefix.Length + macro.Length, edit.Start);
        Assert.Equal(0, edit.Length);
        Assert.StartsWith(prefix + macro, updated);
        Assert.EndsWith(suffix, updated);
        Assert.Contains("// <sequelnet-generated record=\"MyRecord\">", edit.Text);
        Assert.Contains("public partial class MyRecord :", edit.Text);
        Assert.DoesNotContain("\n", edit.Text.Replace(newline, string.Empty));
        Assert.DoesNotContain("\r", edit.Text.Replace(newline, string.Empty));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CreateAsync_Uses_The_Selected_Or_Caret_Macro_Among_Multiple_Macros(bool useSelection)
    {
        var firstMacro = Macro("FirstRecord", "\n");
        var secondMacro = Macro("SecondRecord", "\n");
        var prefix = firstMacro + "\n\n";
        var document = prefix + secondMacro;

        var edit = await CreateAsync(
            document,
            selectionStart: useSelection ? prefix.Length : 0,
            selectionLength: useSelection ? secondMacro.Length : 0,
            caretOffset: useSelection ? 3 : prefix.Length + 3);

        Assert.Equal(document.Length, edit.Start);
        Assert.Contains("// <sequelnet-generated record=\"SecondRecord\">", edit.Text);
        Assert.DoesNotContain("public partial class FirstRecord", edit.Text);
        Assert.StartsWith(document, Apply(document, edit));
    }

    [Fact]
    public async Task CreateAsync_Updates_The_Existing_Region_Idempotently()
    {
        var macro = Macro("MyRecord", "\n");
        const string suffix = "\npublic partial class MyRecord { public int Custom => 42; }\n";
        var original = macro + suffix;
        var first = await CreateAsync(original, caretOffset: 3);
        var generated = Apply(original, first);

        var second = await CreateAsync(generated, caretOffset: 3);

        Assert.True(second.Length > 0);
        Assert.Equal(generated, Apply(generated, second));
        Assert.EndsWith(suffix, Apply(generated, second));
    }

    [Theory]
    [InlineData("/// Keep the record documentation.\n")]
    [InlineData("/* Keep this note. */\n")]
    [InlineData("public partial class Custom {}\n")]
    public async Task CreateAsync_Rejects_A_Matching_Region_Separated_By_Source(string interveningSource)
    {
        var document = Macro("MyRecord", "\n") + "\n" + interveningSource +
            "// <sequelnet-generated record=\"MyRecord\">\nold\n// </sequelnet-generated>";

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            CreateAsync(document, caretOffset: 3));

        Assert.Contains("separated only by whitespace", exception.Message);
    }

    [Fact]
    public async Task CreateAsync_Rejects_A_Matching_Named_Region_Before_The_Macro()
    {
        const string prefix = "// <sequelnet-generated record=\"MyRecord\">\nold\n// </sequelnet-generated>\n";
        var document = prefix + Macro("MyRecord", "\n");

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            CreateAsync(document, caretOffset: prefix.Length + 3));

        Assert.Contains("directly follow its macro", exception.Message);
    }

    [Fact]
    public async Task Formatter_Honors_InMemory_EditorConfig_Indentation_And_Brace_Style()
    {
        const string source = "public class Generated\n{\npublic int Value;\n}\n";
        const string config = """
            root = true

            [*.cs]
            indent_style = space
            indent_size = 2
            csharp_new_line_before_open_brace = none
            """;
        var editorConfig = new EditorConfigSource(
            Path.Combine(Path.GetDirectoryName(DocumentPath)!, ".editorconfig"), config);

        var formatted = await GeneratedCodeFormatter.FormatAsync(
            source,
            new GeneratedRegionChange(0, source.Length, source),
            DocumentPath,
            new EditorFormattingSettings(4, 4, false),
            new[] { editorConfig },
            CancellationToken.None);

        Assert.Contains("public class Generated {", formatted);
        Assert.Contains("\n  public int Value;", formatted);
        Assert.DoesNotContain("\n    public int Value;", formatted);
    }

    [Theory]
    [InlineData(2, 4, false, "  ")]
    [InlineData(4, 4, true, "\t")]
    public async Task Formatter_Uses_Active_Editor_Indentation_When_EditorConfig_Is_Absent(
        int indentSize,
        int tabSize,
        bool useTabs,
        string expectedIndentation)
    {
        const string source = "public class Generated\n{\npublic int Value;\n}\n";

        var formatted = await GeneratedCodeFormatter.FormatAsync(
            source,
            new GeneratedRegionChange(0, source.Length, source),
            DocumentPath,
            new EditorFormattingSettings(indentSize, tabSize, useTabs),
            Array.Empty<EditorConfigSource>(),
            CancellationToken.None);

        Assert.Contains("\n" + expectedIndentation + "public int Value;", formatted);
    }

    [Theory]
    [InlineData("\n")]
    [InlineData("\r\n")]
    public async Task Formatter_Formats_Only_The_Nested_Region_With_The_Document_Newline(string newline)
    {
        var prefix = "// Keep spacing:  שלום 😀" + newline + "namespace Example" + newline + "{" + newline;
        var source = "public class Generated" + newline + "{" + newline + "public int Value;" + newline + "}";
        var suffix = newline + "}" + newline + "// Keep spacing:  😀";
        var document = prefix + source + suffix;

        var formatted = await GeneratedCodeFormatter.FormatAsync(
            document,
            new GeneratedRegionChange(prefix.Length, source.Length, source),
            DocumentPath,
            new EditorFormattingSettings(2, 4, false),
            Array.Empty<EditorConfigSource>(),
            CancellationToken.None);
        Assert.Contains(newline + "    public int Value;", formatted);
        Assert.DoesNotContain("namespace Example", formatted);
        Assert.DoesNotContain("// Keep spacing:", formatted);
        Assert.DoesNotContain("\n", formatted.Replace(newline, string.Empty));
        Assert.DoesNotContain("\r", formatted.Replace(newline, string.Empty));
    }

    [Theory]
    [InlineData("\n")]
    [InlineData("\r\n")]
    public async Task CreateAsync_Formats_The_First_Generated_Line_Without_Reformatting_The_Macro(string newline)
    {
        var prefix = "namespace Example" + newline + "{" + newline + "    ";
        var macro = Macro("MyRecord", newline).Replace(newline, newline + "    ");
        var suffix = newline + "    public partial class Custom {}" + newline + "}";
        var document = prefix + macro + suffix;
        var config = new EditorConfigSource(
            Path.Combine(Path.GetDirectoryName(DocumentPath)!, ".editorconfig"),
            "root = true\n[*.cs]\nindent_style = space\nindent_size = 2\ncsharp_new_line_before_open_brace = none\n");

        var edit = await GenerationEdit.CreateAsync(
            document, 0, 0, prefix.Length + 3, DocumentPath,
            new EditorFormattingSettings(4, 4, false), new[] { config }, CancellationToken.None);
        var updated = Apply(document, edit);

        Assert.StartsWith(prefix + macro, updated);
        Assert.EndsWith(suffix, updated);
        Assert.Matches("(?m)^  public partial class MyRecord[^\\r\\n]*\\{", updated);

        var repeated = await GenerationEdit.CreateAsync(
            updated, 0, 0, prefix.Length + 3, DocumentPath,
            new EditorFormattingSettings(4, 4, false), new[] { config }, CancellationToken.None);
        Assert.Equal(updated, Apply(updated, repeated));
    }

    private static Task<GenerationEdit> CreateAsync(
        string document,
        int selectionStart = 0,
        int selectionLength = 0,
        int caretOffset = 0)
    {
        return GenerationEdit.CreateAsync(
            document,
            selectionStart,
            selectionLength,
            caretOffset,
            DocumentPath,
            new EditorFormattingSettings(4, 4, false),
            Array.Empty<EditorConfigSource>(),
            CancellationToken.None);
    }

    private static string Macro(string recordName, string newline)
    {
        return string.Join(newline, "/*", recordName, "records", "Id: PRIMARY KEY; INT;", "*/");
    }

    private static string Apply(string document, GenerationEdit edit)
    {
        return document.Substring(0, edit.Start) + edit.Text + document.Substring(edit.Start + edit.Length);
    }
}
