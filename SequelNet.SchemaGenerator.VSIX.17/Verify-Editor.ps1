param(
    [Parameter(Mandatory = $true)]
    [ValidateRange(1, [int]::MaxValue)]
    [int]$TestProcessId,
    [ValidateSet('EditMenu', 'Toolbar')]
    [string]$CommandSurface = 'EditMenu'
)

$ErrorActionPreference = 'Stop'
if ([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA')
{
    throw 'Run this script with Windows PowerShell: powershell -NoProfile -STA -File Verify-Editor.ps1 -TestProcessId <PID>'
}
$process = Get-CimInstance Win32_Process -Filter "ProcessId = $TestProcessId"
if ($null -eq $process -or $process.Name -ne 'devenv.exe' -or
    $process.CommandLine -notmatch '(?i)(?:^|\s)/RootSuffix(?:\s|:)')
{
    throw 'The supplied process must be an experimental devenv.exe started with /RootSuffix. Normal IDEs are refused.'
}

Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
if (-not ('SequelNetEditorSmokeAutomation' -as [type]))
{
    Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;

public static class SequelNetEditorSmokeAutomation
{
    [DllImport("ole32.dll")]
    private static extern int GetRunningObjectTable(int reserved, out IRunningObjectTable table);
    [DllImport("ole32.dll")]
    private static extern int CreateBindCtx(int reserved, out IBindCtx context);

    public static object FindDte(int processId)
    {
        IRunningObjectTable table;
        Marshal.ThrowExceptionForHR(GetRunningObjectTable(0, out table));
        IEnumMoniker enumerator;
        table.EnumRunning(out enumerator);
        IBindCtx context;
        Marshal.ThrowExceptionForHR(CreateBindCtx(0, out context));
        var monikers = new IMoniker[1];
        try
        {
            while (enumerator.Next(1, monikers, IntPtr.Zero) == 0)
            {
                try
                {
                    string name;
                    monikers[0].GetDisplayName(context, null, out name);
                    if (name.StartsWith("!VisualStudio.DTE.", StringComparison.Ordinal) &&
                        name.EndsWith(":" + processId, StringComparison.Ordinal))
                    {
                        object instance;
                        table.GetObject(monikers[0], out instance);
                        return instance;
                    }
                }
                finally
                {
                    Marshal.ReleaseComObject(monikers[0]);
                }
            }
            return null;
        }
        finally
        {
            Marshal.ReleaseComObject(context);
            Marshal.ReleaseComObject(enumerator);
            Marshal.ReleaseComObject(table);
        }
    }
}
'@
}

function Assert-Smoke([bool]$Condition, [string]$Description)
{
    if (-not $Condition)
    {
        throw "[ASSERT] ${Description}: FAIL"
    }
    Write-Host "[ASSERT] ${Description}: PASS"
}

function Assert-NoModal
{
    $filter = New-Object System.Windows.Automation.PropertyCondition(
        [System.Windows.Automation.AutomationElement]::ProcessIdProperty, $TestProcessId)
    foreach ($window in [System.Windows.Automation.AutomationElement]::RootElement.FindAll(
        [System.Windows.Automation.TreeScope]::Children, $filter))
    {
        $windowType = New-Object System.Windows.Automation.PropertyCondition(
            [System.Windows.Automation.AutomationElement]::ControlTypeProperty, [System.Windows.Automation.ControlType]::Window)
        foreach ($dialog in @($window) + @($window.FindAll([System.Windows.Automation.TreeScope]::Descendants, $windowType)))
        {
            $pattern = $null
            if ($dialog.TryGetCurrentPattern([System.Windows.Automation.WindowPattern]::Pattern, [ref]$pattern) -and
                $pattern.Current.IsModal)
            {
                throw "The experimental IDE opened a modal dialog: $($dialog.Current.Name)"
            }
        }
    }
}

function Wait-Smoke([scriptblock]$Condition, [string]$Description)
{
    $deadline = [DateTime]::UtcNow.AddSeconds(30)
    do
    {
        Assert-NoModal
        try
        {
            if (& $Condition)
            {
                Assert-Smoke $true $Description
                return
            }
        }
        catch [Runtime.InteropServices.COMException]
        {
            if ($_.Exception.HResult -notin @(-2147418111, -2147417846))
            {
                throw
            }
        }
        catch [System.Windows.Automation.ElementNotAvailableException]
        {
            # Visual Studio may recreate controls while opening a menu or editor.
        }
        Start-Sleep -Milliseconds 250
    } while ([DateTime]::UtcNow -lt $deadline)
    throw "[ASSERT] ${Description}: FAIL (timed out after 30 seconds)"
}

function Get-BufferText
{
    return $textDocument.StartPoint.CreateEditPoint().GetText($textDocument.EndPoint)
}

$dte = [SequelNetEditorSmokeAutomation]::FindDte($TestProcessId)
Assert-Smoke ($null -ne $dte) 'Attached only to the supplied experimental IDE'
$originalDocument = $dte.ActiveDocument
$scratchDocument = $null
$toolbar = $null
$fixtureDirectory = Join-Path (Split-Path -Parent $PSScriptRoot) ("_Debug\VsixEditorSmoke\" + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $fixtureDirectory -Force | Out-Null
$fixturePath = Join-Path $fixtureDirectory 'Records.cs'
$prefix = "// Preserve handwritten שלום 😀`r`nnamespace EditorSmoke`r`n{`r`n    "
$macro = "/*`r`n    SmokeRecord`r`n    smoke_records`r`n    Id: PRIMARY KEY; INT;`r`n    */"
$suffix = "`r`n`r`n    public partial class Custom { public int Value => 42; }`r`n}`r`n"
[IO.File]::WriteAllText($fixturePath, $prefix + $macro + $suffix)
[IO.File]::WriteAllText((Join-Path $fixtureDirectory '.editorconfig'),
    "root = true`r`n`r`n[*.cs]`r`nindent_style = space`r`nindent_size = 2`r`ncsharp_new_line_before_open_brace = none`r`n")
try
{
    $dte.MainWindow.Visible = $true
    $dte.MainWindow.Activate()
    $fixtureWindow = $dte.ItemOperations.OpenFile($fixturePath)
    $fixtureWindow.Activate()
    Wait-Smoke {
        $script:scratchDocument = $dte.ActiveDocument
        if ($null -eq $script:scratchDocument -or $script:scratchDocument.FullName -ne $fixturePath)
        {
            return $false
        }
        $script:textDocument = $script:scratchDocument.Object('TextDocument')
        return $null -ne $script:textDocument
    } 'Scratch C# editor is ready'
    $before = ($prefix + $macro + $suffix).Replace('    Id: PRIMARY KEY; INT;',
        "    Id: PRIMARY KEY; INT;`r`n    Name: NVARCHAR(100);")
    $textDocument.StartPoint.CreateEditPoint().ReplaceText($textDocument.EndPoint, $before, 0)
    $caret = $before.IndexOf('SmokeRecord') + 3
    $textDocument.Selection.MoveToAbsoluteOffset($before.Substring(0, $caret).Replace("`r`n", "`n").Length + 1, $false)
    $scratchDocument.Activate()
    Assert-Smoke (-not $scratchDocument.Saved) 'Macro changes remain unsaved'
    $root = [System.Windows.Automation.AutomationElement]::FromHandle((Get-Process -Id $TestProcessId).MainWindowHandle)
    $commandName = New-Object System.Windows.Automation.PropertyCondition(
        [System.Windows.Automation.AutomationElement]::NameProperty, 'Generate or update DAL class from selection')
    $script:commandButton = $null
    if ($CommandSurface -eq 'EditMenu')
    {
        $menuName = New-Object System.Windows.Automation.PropertyCondition(
            [System.Windows.Automation.AutomationElement]::NameProperty, 'Edit')
        $menuType = New-Object System.Windows.Automation.PropertyCondition(
            [System.Windows.Automation.AutomationElement]::ControlTypeProperty, [System.Windows.Automation.ControlType]::MenuItem)
        $editMenuCondition = [System.Windows.Automation.AndCondition]::new($menuName, $menuType)
        $commandCondition = [System.Windows.Automation.AndCondition]::new($commandName, $menuType)
        $processCondition = New-Object System.Windows.Automation.PropertyCondition(
            [System.Windows.Automation.AutomationElement]::ProcessIdProperty, $TestProcessId)
        Wait-Smoke {
            $editMenu = $root.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $editMenuCondition)
            if ($null -eq $editMenu)
            {
                return $false
            }

            $menu = $editMenu.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern)
            $menu.Expand()
            $windows = [System.Windows.Automation.AutomationElement]::RootElement.FindAll(
                [System.Windows.Automation.TreeScope]::Children, $processCondition)
            foreach ($window in $windows)
            {
                foreach ($item in $window.FindAll([System.Windows.Automation.TreeScope]::Descendants, $commandCondition))
                {
                    if ($item.Current.IsEnabled -and -not $item.Current.IsOffscreen)
                    {
                        $script:commandButton = $item
                        return $true
                    }
                }
            }
            $menu.Collapse()
            return $false
        } 'Generation command is visible and enabled in the real Edit menu'
    }
    else
    {
        $toolbar = $dte.CommandBars.Item('Text Editor')
        $toolbarWasVisible = $toolbar.Visible
        $toolbar.Visible = $true
        $toolbarName = New-Object System.Windows.Automation.PropertyCondition(
            [System.Windows.Automation.AutomationElement]::NameProperty, 'Text Editor')
        Wait-Smoke {
            foreach ($candidate in $root.FindAll([System.Windows.Automation.TreeScope]::Descendants, $toolbarName))
            {
                if ($candidate.Current.ControlType -ne [System.Windows.Automation.ControlType]::ToolBar)
                {
                    continue
                }
                $script:commandButton = $candidate.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $commandName)
                if ($null -ne $script:commandButton -and -not $script:commandButton.Current.IsOffscreen -and
                    $script:commandButton.Current.IsEnabled) { return $true }
            }
            return $false
        } 'Generation command is visible and enabled on the real Text Editor toolbar'
    }
    $script:commandButton.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
    Wait-Smoke { (Get-BufferText).Contains('// <sequelnet-generated record="SmokeRecord">') } "Unsaved macro generates code through $CommandSurface"
    Wait-Smoke {
        $selected = $textDocument.Selection.Text
        return $selected.Contains('// <sequelnet-generated') -and $selected.Contains('// </sequelnet-generated>')
    } 'Complete generated region is selected'
    $after = Get-BufferText
    [IO.File]::WriteAllText((Join-Path $fixtureDirectory 'after-generation.txt'), $after)
    $expectedPrefix = $before.Substring(0, $before.IndexOf('*/') + 2)
    Assert-Smoke ($after.StartsWith($expectedPrefix) -and $after.EndsWith($suffix)) 'Handwritten source and Unicode remain unchanged'
    Assert-Smoke ($after -match '(?m)^  public partial class SmokeRecord[^\r\n]*\{') '.editorconfig controls two-space indentation and same-line class brace'
    Assert-Smoke ($textDocument.Selection.Text.Contains('Name')) 'Generated code includes the unsaved field addition'
    $dte.ExecuteCommand('Edit.Undo')
    Wait-Smoke { (Get-BufferText) -ceq $before } 'One Undo restores the exact pre-generation buffer'
    $dte.ExecuteCommand('Edit.Redo')
    Wait-Smoke { (Get-BufferText) -ceq $after } 'One Redo restores the exact formatted result'
    Write-Host "[OK] Editor regression passed. Scratch fixture: $fixturePath"
}
finally
{
    try
    {
        if ($null -ne $scratchDocument)
        {
            $scratchDocument.Close(2)
        }
    }
    catch
    {
        Write-Warning "Could not close the scratch document: $($_.Exception.Message)"
    }
    try
    {
        if ($null -ne $toolbar)
        {
            $toolbar.Visible = $toolbarWasVisible
        }
    }
    catch
    {
        Write-Warning "Could not restore toolbar visibility: $($_.Exception.Message)"
    }
    try
    {
        if ($null -ne $originalDocument)
        {
            $originalDocument.Activate()
        }
    }
    catch
    {
        Write-Warning "Could not reactivate the original document: $($_.Exception.Message)"
    }
}
