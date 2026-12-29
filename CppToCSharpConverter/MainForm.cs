using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using CppToCSharpConverter.Core;
using CppToCSharpConverter.Models;

namespace CppToCSharpConverter
{
    public partial class MainForm : Form
    {
        private readonly BatchConverter _converter = new BatchConverter();
        private CancellationTokenSource _cts;
        private BatchConversionResult _lastBatchResult;
        private List<CompileDiagnostic> _currentDiagnostics = new List<CompileDiagnostic>();

        public MainForm()
        {
            InitializeComponent();
        }

        private void MainForm_Load(object sender, EventArgs e)
        {
            if (splitSingle.Width > 450)
            {
                splitSingle.Panel1MinSize = 200;
                splitSingle.Panel2MinSize = 200;
                splitSingle.SplitterDistance = splitSingle.Width / 2;
            }
        }

        // ==================== SINGLE / PAIRED FILE MODE ====================

        private void BtnBrowseSingleHeader_Click(object sender, EventArgs e)
        {
            using (var dlg = new OpenFileDialog { Filter = "C++ Header Files (*.h;*.hpp;*.hh;*.hxx)|*.h;*.hpp;*.hh;*.hxx|All Files (*.*)|*.*" })
            {
                if (dlg.ShowDialog() == DialogResult.OK)
                {
                    txtSingleHeaderPath.Text = dlg.FileName;
                    txtHeaderEditor.Text = File.ReadAllText(dlg.FileName);
                    tabSingleInput.SelectedTab = tabSingleHeaderCode;

                    // Auto-load matching .cpp sibling if present and source box is empty
                    if (string.IsNullOrWhiteSpace(txtSingleSourcePath.Text))
                    {
                        string siblingCpp = Path.ChangeExtension(dlg.FileName, ".cpp");
                        if (File.Exists(siblingCpp))
                        {
                            txtSingleSourcePath.Text = siblingCpp;
                            txtSourceEditor.Text = File.ReadAllText(siblingCpp);
                            lblSingleStatus.Text = "Auto-paired matching implementation: " + Path.GetFileName(siblingCpp);
                        }
                    }
                }
            }
        }

        private void BtnBrowseSingleSource_Click(object sender, EventArgs e)
        {
            using (var dlg = new OpenFileDialog { Filter = "C++ Source Files (*.cpp;*.cc;*.cxx;*.c)|*.cpp;*.cc;*.cxx;*.c|All Files (*.*)|*.*" })
            {
                if (dlg.ShowDialog() == DialogResult.OK)
                {
                    txtSingleSourcePath.Text = dlg.FileName;
                    txtSourceEditor.Text = File.ReadAllText(dlg.FileName);
                    tabSingleInput.SelectedTab = tabSingleSourceCode;

                    // Auto-load matching .h sibling if present and header box is empty
                    if (string.IsNullOrWhiteSpace(txtSingleHeaderPath.Text))
                    {
                        string siblingH = Path.ChangeExtension(dlg.FileName, ".h");
                        if (!File.Exists(siblingH)) siblingH = Path.ChangeExtension(dlg.FileName, ".hpp");
                        if (File.Exists(siblingH))
                        {
                            txtSingleHeaderPath.Text = siblingH;
                            txtHeaderEditor.Text = File.ReadAllText(siblingH);
                            lblSingleStatus.Text = "Auto-paired matching header: " + Path.GetFileName(siblingH);
                        }
                    }
                }
            }
        }

        private void BtnSingleConvert_Click(object sender, EventArgs e)
        {
            string headerText = txtHeaderEditor.Text;
            string sourceText = txtSourceEditor.Text;

            if (string.IsNullOrWhiteSpace(headerText) && string.IsNullOrWhiteSpace(sourceText))
            {
                MessageBox.Show("Please load or paste a C++ header (.h) or source (.cpp) file first.", "No Input", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            string stem = "ConvertedUnit";
            if (!string.IsNullOrWhiteSpace(txtSingleSourcePath.Text))
                stem = Path.GetFileNameWithoutExtension(txtSingleSourcePath.Text);
            else if (!string.IsNullOrWhiteSpace(txtSingleHeaderPath.Text))
                stem = Path.GetFileNameWithoutExtension(txtSingleHeaderPath.Text);

            var options = new ConversionOptions
            {
                RootNamespace = string.IsNullOrWhiteSpace(txtSingleNamespace.Text) ? "ConvertedCpp" : txtSingleNamespace.Text.Trim(),
                ConvertStructsToClasses = chkSingleStructsAsClasses.Checked,
                MapAtlColumnMaps = chkSingleAtlMap.Checked
            };

            FileConversionResult res = _converter.ConvertStandalone(headerText, sourceText, stem, options);
            if (res.Success)
            {
                txtCSharpOutput.Text = res.GeneratedCode;
                lblSingleStatus.Text = string.Format("Converted successfully. TODO items flagged: {0}", res.TodoCount);
            }
            else
            {
                MessageBox.Show("Conversion failed: " + res.ErrorMessage, "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void BtnSingleSave_Click(object sender, EventArgs e)
        {
            if (string.IsNullOrWhiteSpace(txtCSharpOutput.Text))
            {
                MessageBox.Show("Convert a file first before saving.", "Nothing to Save", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            string defaultName = "Converted.cs";
            if (!string.IsNullOrWhiteSpace(txtSingleSourcePath.Text))
                defaultName = Path.GetFileNameWithoutExtension(txtSingleSourcePath.Text) + ".cs";
            else if (!string.IsNullOrWhiteSpace(txtSingleHeaderPath.Text))
                defaultName = Path.GetFileNameWithoutExtension(txtSingleHeaderPath.Text) + ".cs";

            using (var dlg = new SaveFileDialog { Filter = "C# Source File (*.cs)|*.cs", FileName = defaultName })
            {
                if (dlg.ShowDialog() == DialogResult.OK)
                {
                    File.WriteAllText(dlg.FileName, txtCSharpOutput.Text, new UTF8Encoding(true));
                    lblSingleStatus.Text = "Saved: " + dlg.FileName;
                }
            }
        }

        private void BtnSingleCopy_Click(object sender, EventArgs e)
        {
            if (!string.IsNullOrWhiteSpace(txtCSharpOutput.Text))
            {
                Clipboard.SetText(txtCSharpOutput.Text);
                lblSingleStatus.Text = "Generated C# copied to clipboard.";
            }
        }

        private async void BtnSingleCompileCheck_Click(object sender, EventArgs e)
        {
            if (string.IsNullOrWhiteSpace(txtCSharpOutput.Text))
            {
                MessageBox.Show("Generate C# output first.", "Compile Check", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            string codeToCheck = txtCSharpOutput.Text;
            string ns = string.IsNullOrWhiteSpace(txtSingleNamespace.Text) ? "ConvertedCpp" : txtSingleNamespace.Text.Trim();
            lblSingleStatus.Text = "Running C# compile check...";
            btnSingleCompileCheck.Enabled = false;

            try
            {
                CompileCheckResult res = await Task.Run(() =>
                    CSharpCompileChecker.RunSingleSnippetCompileCheck(codeToCheck, ns));

                var sb = new StringBuilder();
                sb.AppendLine("Compiler: " + res.CompilerUsed);
                sb.AppendLine(string.Format("Result: {0} Errors, {1} Warnings", res.ErrorCount, res.WarningCount));
                sb.AppendLine();
                foreach (var d in res.Diagnostics.Take(30))
                {
                    sb.AppendLine(string.Format("[{0}] Line {1}: {2} - {3}", d.IsWarning ? "WARN" : "ERR", d.Line, d.ErrorCode, d.Message));
                }
                if (res.Diagnostics.Count > 30)
                    sb.AppendLine("... (" + (res.Diagnostics.Count - 30) + " more diagnostics)");

                lblSingleStatus.Text = string.Format("Compile Check: {0} Errors, {1} Warnings", res.ErrorCount, res.WarningCount);
                MessageBox.Show(sb.ToString(), "Single File Compile Check", MessageBoxButtons.OK,
                    res.ErrorCount == 0 ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
            }
            catch (Exception ex)
            {
                lblSingleStatus.Text = "Compile check error: " + ex.Message;
                MessageBox.Show("Compile check failed:\n" + ex.Message, "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                btnSingleCompileCheck.Enabled = true;
            }
        }

        // ==================== BULK FOLDER CONVERSION MODE ====================

        private void BtnBrowseBulkInput_Click(object sender, EventArgs e)
        {
            using (var dlg = new FolderBrowserDialog { Description = "Select Root Folder Containing C++ Files (.h/.cpp)" })
            {
                if (dlg.ShowDialog() == DialogResult.OK)
                {
                    txtBulkInputFolder.Text = dlg.SelectedPath;
                    if (string.IsNullOrWhiteSpace(txtBulkOutputFolder.Text))
                    {
                        txtBulkOutputFolder.Text = Path.Combine(dlg.SelectedPath, "ConvertedCSharp");
                    }
                    string folderName = Path.GetFileName(dlg.SelectedPath.TrimEnd(Path.DirectorySeparatorChar));
                    if (!string.IsNullOrWhiteSpace(folderName))
                    {
                        string valid = CppTextUtils.MakeValidCSharpClassName(folderName);
                        txtBulkProjectName.Text = valid + ".Net48";
                        txtBulkNamespace.Text = valid;
                    }
                }
            }
        }

        private void BtnBrowseBulkOutput_Click(object sender, EventArgs e)
        {
            using (var dlg = new FolderBrowserDialog { Description = "Select Output Folder for Generated C# Project" })
            {
                if (dlg.ShowDialog() == DialogResult.OK)
                {
                    txtBulkOutputFolder.Text = dlg.SelectedPath;
                }
            }
        }

        private async void BtnStartBulk_Click(object sender, EventArgs e)
        {
            string inputFolder = txtBulkInputFolder.Text.Trim();
            string outputFolder = txtBulkOutputFolder.Text.Trim();

            if (string.IsNullOrWhiteSpace(inputFolder) || !Directory.Exists(inputFolder))
            {
                MessageBox.Show("Please select a valid C++ source folder.", "Invalid Folder", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            if (string.IsNullOrWhiteSpace(outputFolder))
            {
                outputFolder = Path.Combine(inputFolder, "ConvertedCSharp");
                txtBulkOutputFolder.Text = outputFolder;
            }

            var options = new ConversionOptions
            {
                RootNamespace = string.IsNullOrWhiteSpace(txtBulkNamespace.Text) ? "ConvertedCpp" : txtBulkNamespace.Text.Trim(),
                ProjectName = string.IsNullOrWhiteSpace(txtBulkProjectName.Text) ? "ConvertedCppProject" : txtBulkProjectName.Text.Trim(),
                PairHeaderAndSourceFiles = chkBulkPairFiles.Checked,
                ScanVcxprojOnly = chkBulkVcxprojOnly.Checked,
                GenerateRuntimeHelpers = chkBulkRuntimeHelpers.Checked,
                GenerateCsproj = chkBulkGenerateCsproj.Checked,
                GenerateSolution = chkBulkGenerateCsproj.Checked,
                RunCompileCheck = chkBulkCompileCheck.Checked,
                GenerateExternalBaseStubs = chkBulkExternalStubs.Checked,
                ConvertStructsToClasses = true,
                MapAtlColumnMaps = true
            };

            btnStartBulk.Enabled = false;
            btnCancelBulk.Enabled = true;
            btnOpenOutputFolder.Enabled = false;
            btnOpenCompileReport.Enabled = false;
            txtBulkLog.Clear();
            dgvCompileErrors.Rows.Clear();
            txtErrorSummary.Clear();
            progressBulk.Value = 0;

            _cts = new CancellationTokenSource();
            var progress = new Progress<BatchProgressInfo>(p =>
            {
                progressBulk.Value = Math.Max(0, Math.Min(100, p.Percent));
                lblBulkStatus.Text = p.Stage + ": " + p.Message;
            });

            try
            {
                _lastBatchResult = await Task.Run(() =>
                    _converter.ConvertBulkFolder(inputFolder, outputFolder, options, progress, _cts.Token));

                DisplayBatchResults(_lastBatchResult);
            }
            catch (OperationCanceledException)
            {
                lblBulkStatus.Text = "Bulk conversion cancelled by user.";
            }
            catch (Exception ex)
            {
                lblBulkStatus.Text = "Error: " + ex.Message;
                MessageBox.Show("Bulk conversion failed:\n" + ex.Message, "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                btnStartBulk.Enabled = true;
                btnCancelBulk.Enabled = false;
                if (_cts != null) { _cts.Dispose(); _cts = null; }
            }
        }

        private void BtnCancelBulk_Click(object sender, EventArgs e)
        {
            if (_cts != null) _cts.Cancel();
        }

        private void DisplayBatchResults(BatchConversionResult res)
        {
            var log = new StringBuilder();
            log.AppendLine("=== Bulk Conversion Summary ===");
            log.AppendLine("Output Folder  : " + res.OutputFolder);
            log.AppendLine(string.Format("Units Converted: {0} / {1} (Failed: {2})", res.SucceededCount, res.TotalUnitsProcessed, res.FailedCount));
            log.AppendLine("Total TODOs    : " + res.TotalTodoCount);
            log.AppendLine("Elapsed Time   : " + res.Elapsed.TotalSeconds.ToString("0.00") + "s");
            if (!string.IsNullOrEmpty(res.GeneratedCsprojPath))
                log.AppendLine("Generated .csproj: " + res.GeneratedCsprojPath);
            if (!string.IsNullOrEmpty(res.GeneratedSolutionPath))
                log.AppendLine("Generated .sln   : " + res.GeneratedSolutionPath);
            log.AppendLine();

            foreach (var f in res.FileResults)
            {
                if (f.Success)
                    log.AppendLine(string.Format("[OK]   {0,-42} -> {1} (TODOs: {2})", f.InputDescription, Path.GetFileName(f.OutputFilePath), f.TodoCount));
                else
                    log.AppendLine(string.Format("[FAIL] {0,-42} -> {1}", f.InputDescription, f.ErrorMessage));
            }
            txtBulkLog.Text = log.ToString();

            btnOpenOutputFolder.Enabled = Directory.Exists(res.OutputFolder);

            if (res.CompileResult != null && res.CompileResult.Executed)
            {
                _currentDiagnostics = res.CompileResult.Diagnostics;
                PopulateErrorCodeFilter(res.CompileResult);
                RefreshErrorGrid();

                var sum = new StringBuilder();
                sum.AppendLine("Compiler Used : " + res.CompileResult.CompilerUsed);
                sum.AppendLine("Status        : " + (res.CompileResult.Succeeded ? "PASSED (0 Errors)" : "FAILED"));
                sum.AppendLine("Total Errors  : " + res.CompileResult.ErrorCount);
                sum.AppendLine("Total Warnings: " + res.CompileResult.WarningCount);
                if (!string.IsNullOrEmpty(res.CompileResult.ReportTxtPath))
                    sum.AppendLine("Text Report   : " + res.CompileResult.ReportTxtPath);
                if (!string.IsNullOrEmpty(res.CompileResult.ReportCsvPath))
                    sum.AppendLine("CSV Report    : " + res.CompileResult.ReportCsvPath);
                sum.AppendLine();
                sum.AppendLine("--- Errors Grouped by Compiler Code ---");
                foreach (var kv in res.CompileResult.ErrorCountsByCode.OrderByDescending(k => k.Value))
                {
                    sum.AppendLine(string.Format("  {0,-10} : {1}", kv.Key, kv.Value));
                }
                txtErrorSummary.Text = sum.ToString();

                btnOpenCompileReport.Enabled = !string.IsNullOrEmpty(res.CompileResult.ReportTxtPath) && File.Exists(res.CompileResult.ReportTxtPath);
                lblBulkStatus.Text = string.Format("Done ({0} files). Compile check: {1} errors, {2} warnings.",
                    res.SucceededCount, res.CompileResult.ErrorCount, res.CompileResult.WarningCount);

                if (res.CompileResult.ErrorCount > 0)
                    tabBulkResults.SelectedTab = tabBulkErrors;
            }
        }

        private void PopulateErrorCodeFilter(CompileCheckResult compileResult)
        {
            cmbErrorCodeFilter.Items.Clear();
            cmbErrorCodeFilter.Items.Add("ALL");
            foreach (var code in compileResult.ErrorCountsByCode.OrderByDescending(k => k.Value).Select(k => k.Key))
            {
                cmbErrorCodeFilter.Items.Add(code);
            }
            cmbErrorCodeFilter.SelectedIndex = 0;
        }

        private void ErrorFilter_Changed(object sender, EventArgs e)
        {
            RefreshErrorGrid();
        }

        private void RefreshErrorGrid()
        {
            dgvCompileErrors.Rows.Clear();
            if (_currentDiagnostics == null) return;

            string selectedCode = cmbErrorCodeFilter.SelectedItem as string;
            bool errorsOnly = chkErrorsOnly.Checked;

            foreach (var d in _currentDiagnostics)
            {
                if (errorsOnly && d.IsWarning) continue;
                if (!string.IsNullOrEmpty(selectedCode) && selectedCode != "ALL" && !string.Equals(d.ErrorCode, selectedCode, StringComparison.OrdinalIgnoreCase))
                    continue;

                dgvCompileErrors.Rows.Add(
                    d.IsWarning ? "Warning" : "Error",
                    d.ErrorCode,
                    d.FileName,
                    d.Line,
                    d.Column,
                    d.Message);
            }
        }

        private void BtnOpenOutputFolder_Click(object sender, EventArgs e)
        {
            if (_lastBatchResult != null && Directory.Exists(_lastBatchResult.OutputFolder))
            {
                Process.Start("explorer.exe", _lastBatchResult.OutputFolder);
            }
        }

        private void BtnOpenCompileReport_Click(object sender, EventArgs e)
        {
            if (_lastBatchResult != null && _lastBatchResult.CompileResult != null && File.Exists(_lastBatchResult.CompileResult.ReportTxtPath))
            {
                Process.Start(_lastBatchResult.CompileResult.ReportTxtPath);
            }
        }
    }
}
