using Microsoft.VisualStudio.Extensibility;
using Microsoft.VisualStudio.Extensibility.Commands;

namespace SequelNet.SchemaGenerator.VSIX;

[VisualStudioContribution]
public sealed class SchemaGeneratorExtension : Extension
{
    // Retain the Marketplace identity so this package updates the existing extension.
    public override ExtensionConfiguration ExtensionConfiguration => new()
    {
        RequiresInProcessHosting = false,
        Metadata = new(
            "SequelNet.SchemaGenerator.VSIX.176ea402-5f99-4669-b815-0121310c482e",
            ExtensionAssemblyVersion,
            "Daniel Cohen Gindi",
            "SequelNet Schema Generator",
            "Generates or updates SequelNet DAL code from an editor macro or selection.")
        {
            MoreInfo = "https://github.com/danielgindi/SequelNet",
            License = "LICENSE",
            Icon = "Resources/Package.ico",
            Preview = false,
            InstallationTargetVersion = "[18.13,19.0)",
            InstallationTargetArchitecture = VisualStudioArchitecture.Amd64,
            DotnetTargetVersions = [DotnetTarget.Net10]
        }
    };

    [VisualStudioContribution]
    public static CommandGroupConfiguration GenerateCommandGroup => new(
        // guidSHLMainMenu, IDM_VS_MENU_EDIT.
        GroupPlacement.VsctParent(new Guid("d309f791-903f-11d0-9efc-00a0c911004f"), 0x0081, 0x0600),
        // guidStdEditor, IDM_VS_TOOL_TEXTEDITOR. Toolbar IDs are scoped to their GUID.
        GroupPlacement.VsctParent(new Guid("9adf33d0-8aad-11d0-b606-00a0c922e851"), 0x000e, 0x0100))
    {
        Children = [GroupChild.Command<GenerateCommand>()]
    };
}
