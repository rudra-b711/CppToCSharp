using System.Drawing;
using System.Windows.Forms;

namespace CppToCSharpConverter
{
    partial class MainForm
    {
        private System.ComponentModel.IContainer components = null;

        private TabControl mainTabControl;
        private TabPage tabSingle;
        private TabPage tabBulk;

        // Single File Tab Controls
        private Panel pnlSingleTop;
        private Label lblSingleHeader;
        private TextBox txtSingleHeaderPath;
        private Button btnBrowseSingleHeader;
        private Label lblSingleSource;
        private TextBox txtSingleSourcePath;
        private Button btnBrowseSingleSource;
        private Label lblSingleNs;
        private TextBox txtSingleNamespace;
        private CheckBox chkSingleStructsAsClasses;
        private CheckBox chkSingleAtlMap;
        private Button btnSingleConvert;
        private Button btnSingleSave;
        private Button btnSingleCopy;
        private Button btnSingleCompileCheck;
        private SplitContainer splitSingle;
        private TabControl tabSingleInput;
        private TabPage tabSingleHeaderCode;
        private TabPage tabSingleSourceCode;
        private TextBox txtHeaderEditor;
        private TextBox txtSourceEditor;
        private TextBox txtCSharpOutput;
        private Label lblSingleStatus;

        // Bulk Conversion Tab Controls
        private Panel pnlBulkTop;
        private Label lblBulkInput;
        private TextBox txtBulkInputFolder;
        private Button btnBrowseBulkInput;
        private Label lblBulkOutput;
        private TextBox txtBulkOutputFolder;
        private Button btnBrowseBulkOutput;
        private Label lblBulkProjName;
        private TextBox txtBulkProjectName;
        private Label lblBulkNs;
        private TextBox txtBulkNamespace;
        private CheckBox chkBulkPairFiles;
        private CheckBox chkBulkVcxprojOnly;
        private CheckBox chkBulkRuntimeHelpers;
        private CheckBox chkBulkGenerateCsproj;
        private CheckBox chkBulkCompileCheck;
        private CheckBox chkBulkExternalStubs;
        private Button btnStartBulk;
        private Button btnCancelBulk;
        private Button btnOpenOutputFolder;
        private Button btnOpenCompileReport;
        private ProgressBar progressBulk;
        private Label lblBulkStatus;

        private TabControl tabBulkResults;
        private TabPage tabBulkLog;
        private TabPage tabBulkErrors;
        private TabPage tabBulkSummary;
        private TextBox txtBulkLog;
        private Panel pnlErrorFilter;
        private Label lblFilterCode;
        private ComboBox cmbErrorCodeFilter;
        private CheckBox chkErrorsOnly;
        private DataGridView dgvCompileErrors;
        private TextBox txtErrorSummary;

        protected override void Dispose(bool disposing)
        {
            if (disposing && (components != null))
            {
                components.Dispose();
            }
            base.Dispose(disposing);
        }

        private void InitializeComponent()
        {
            this.components = new System.ComponentModel.Container();
            this.Text = "C++ to C# (.NET Framework 4.8) Converter Utility";
            this.Size = new Size(1240, 820);
            this.MinimumSize = new Size(960, 660);
            this.StartPosition = FormStartPosition.CenterScreen;
            this.Font = new Font("Segoe UI", 9F, FontStyle.Regular);

            this.mainTabControl = new TabControl { Dock = DockStyle.Fill };
            this.tabSingle = new TabPage("Single / Paired File Conversion");
            this.tabBulk = new TabPage("Bulk Folder Conversion & Compile Check");
            this.mainTabControl.TabPages.Add(this.tabSingle);
            this.mainTabControl.TabPages.Add(this.tabBulk);

            InitializeSingleTab();
            InitializeBulkTab();

            this.Controls.Add(this.mainTabControl);
            this.Load += new System.EventHandler(this.MainForm_Load);
        }

        private void InitializeSingleTab()
        {
            this.pnlSingleTop = new Panel { Dock = DockStyle.Top, Height = 122, Padding = new Padding(8) };

            this.lblSingleHeader = new Label { Text = "Header (.h/.hpp):", Location = new Point(10, 14), AutoSize = true };
            this.txtSingleHeaderPath = new TextBox { Location = new Point(125, 11), Width = 440 };
            this.btnBrowseSingleHeader = new Button { Text = "Browse...", Location = new Point(572, 9), Width = 82, Height = 26 };
            this.btnBrowseSingleHeader.Click += new System.EventHandler(this.BtnBrowseSingleHeader_Click);

            this.lblSingleSource = new Label { Text = "Source (.cpp/.c):", Location = new Point(10, 46), AutoSize = true };
            this.txtSingleSourcePath = new TextBox { Location = new Point(125, 43), Width = 440 };
            this.btnBrowseSingleSource = new Button { Text = "Browse...", Location = new Point(572, 41), Width = 82, Height = 26 };
            this.btnBrowseSingleSource.Click += new System.EventHandler(this.BtnBrowseSingleSource_Click);

            this.lblSingleNs = new Label { Text = "Namespace:", Location = new Point(675, 14), AutoSize = true };
            this.txtSingleNamespace = new TextBox { Location = new Point(760, 11), Width = 220, Text = "ConvertedCpp" };

            this.chkSingleStructsAsClasses = new CheckBox { Text = "Structs as C# classes (pointer-safe)", Location = new Point(675, 44), AutoSize = true, Checked = true };
            this.chkSingleAtlMap = new CheckBox { Text = "Map ATL COLUMN_MAP", Location = new Point(925, 44), AutoSize = true, Checked = true };

            this.btnSingleConvert = new Button { Text = "Convert to C#", Location = new Point(10, 80), Width = 130, Height = 30, BackColor = Color.FromArgb(0, 120, 215), ForeColor = Color.White, FlatStyle = FlatStyle.Flat };
            this.btnSingleConvert.Click += new System.EventHandler(this.BtnSingleConvert_Click);

            this.btnSingleSave = new Button { Text = "Save .cs File...", Location = new Point(150, 80), Width = 120, Height = 30 };
            this.btnSingleSave.Click += new System.EventHandler(this.BtnSingleSave_Click);

            this.btnSingleCopy = new Button { Text = "Copy C#", Location = new Point(280, 80), Width = 95, Height = 30 };
            this.btnSingleCopy.Click += new System.EventHandler(this.BtnSingleCopy_Click);

            this.btnSingleCompileCheck = new Button { Text = "Quick Compile Check", Location = new Point(385, 80), Width = 155, Height = 30 };
            this.btnSingleCompileCheck.Click += new System.EventHandler(this.BtnSingleCompileCheck_Click);

            this.lblSingleStatus = new Label { Text = "Ready. Load a .h / .cpp file or paste C++ directly below.", Location = new Point(555, 87), AutoSize = true, ForeColor = Color.DimGray };

            this.pnlSingleTop.Controls.AddRange(new Control[]
            {
                lblSingleHeader, txtSingleHeaderPath, btnBrowseSingleHeader,
                lblSingleSource, txtSingleSourcePath, btnBrowseSingleSource,
                lblSingleNs, txtSingleNamespace, chkSingleStructsAsClasses, chkSingleAtlMap,
                btnSingleConvert, btnSingleSave, btnSingleCopy, btnSingleCompileCheck, lblSingleStatus
            });

            this.splitSingle = new SplitContainer
            {
                Dock = DockStyle.Fill,
                Orientation = Orientation.Vertical
            };

            this.tabSingleInput = new TabControl { Dock = DockStyle.Fill };
            this.tabSingleSourceCode = new TabPage("C++ Implementation (.cpp)");
            this.tabSingleHeaderCode = new TabPage("C++ Header (.h)");

            var monoFont = new Font("Consolas", 9.5F, FontStyle.Regular);
            this.txtSourceEditor = new TextBox { Dock = DockStyle.Fill, Multiline = true, ScrollBars = ScrollBars.Both, WordWrap = false, Font = monoFont, AcceptsTab = true };
            this.txtHeaderEditor = new TextBox { Dock = DockStyle.Fill, Multiline = true, ScrollBars = ScrollBars.Both, WordWrap = false, Font = monoFont, AcceptsTab = true };
            this.txtCSharpOutput = new TextBox { Dock = DockStyle.Fill, Multiline = true, ScrollBars = ScrollBars.Both, WordWrap = false, Font = monoFont, ReadOnly = false };

            this.tabSingleSourceCode.Controls.Add(this.txtSourceEditor);
            this.tabSingleHeaderCode.Controls.Add(this.txtHeaderEditor);
            this.tabSingleInput.TabPages.Add(this.tabSingleSourceCode);
            this.tabSingleInput.TabPages.Add(this.tabSingleHeaderCode);

            var lblOutTitle = new Label { Text = "Generated C# (.NET Framework 4.8) Output", Dock = DockStyle.Top, Height = 24, TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(4, 0, 0, 0), BackColor = Color.FromArgb(240, 240, 240) };

            this.splitSingle.Panel1.Controls.Add(this.tabSingleInput);
            this.splitSingle.Panel2.Controls.Add(this.txtCSharpOutput);
            this.splitSingle.Panel2.Controls.Add(lblOutTitle);

            this.tabSingle.Controls.Add(this.splitSingle);
            this.tabSingle.Controls.Add(this.pnlSingleTop);
        }

        private void InitializeBulkTab()
        {
            this.pnlBulkTop = new Panel { Dock = DockStyle.Top, Height = 215, Padding = new Padding(10) };

            this.lblBulkInput = new Label { Text = "C++ Source Folder:", Location = new Point(12, 14), AutoSize = true };
            this.txtBulkInputFolder = new TextBox { Location = new Point(140, 11), Width = 540 };
            this.btnBrowseBulkInput = new Button { Text = "Browse...", Location = new Point(688, 9), Width = 85, Height = 26 };
            this.btnBrowseBulkInput.Click += new System.EventHandler(this.BtnBrowseBulkInput_Click);

            this.lblBulkOutput = new Label { Text = "Output C# Folder:", Location = new Point(12, 46), AutoSize = true };
            this.txtBulkOutputFolder = new TextBox { Location = new Point(140, 43), Width = 540 };
            this.btnBrowseBulkOutput = new Button { Text = "Browse...", Location = new Point(688, 41), Width = 85, Height = 26 };
            this.btnBrowseBulkOutput.Click += new System.EventHandler(this.BtnBrowseBulkOutput_Click);

            this.lblBulkProjName = new Label { Text = "Project Name:", Location = new Point(795, 14), AutoSize = true };
            this.txtBulkProjectName = new TextBox { Location = new Point(900, 11), Width = 240, Text = "ConvertedCppProject" };

            this.lblBulkNs = new Label { Text = "Root Namespace:", Location = new Point(795, 46), AutoSize = true };
            this.txtBulkNamespace = new TextBox { Location = new Point(900, 43), Width = 240, Text = "ConvertedCpp" };

            this.chkBulkPairFiles = new CheckBox { Text = "Pair matching .h + .cpp into single .cs", Location = new Point(14, 80), AutoSize = true, Checked = true };
            this.chkBulkVcxprojOnly = new CheckBox { Text = "Scan .vcxproj files only", Location = new Point(285, 80), AutoSize = true, Checked = false };
            this.chkBulkRuntimeHelpers = new CheckBox { Text = "Generate CppRuntime.cs", Location = new Point(475, 80), AutoSize = true, Checked = true };

            this.chkBulkGenerateCsproj = new CheckBox { Text = "Generate ready-to-open .csproj (.NET 4.8) & .sln", Location = new Point(14, 106), AutoSize = true, Checked = true };
            this.chkBulkCompileCheck = new CheckBox { Text = "Run automated C# compile check on batch", Location = new Point(345, 106), AutoSize = true, Checked = true };
            this.chkBulkExternalStubs = new CheckBox { Text = "Generate stubs for missing external base classes", Location = new Point(645, 106), AutoSize = true, Checked = false };

            this.btnStartBulk = new Button { Text = "Start Bulk Conversion", Location = new Point(14, 138), Width = 175, Height = 32, BackColor = Color.FromArgb(0, 120, 215), ForeColor = Color.White, FlatStyle = FlatStyle.Flat };
            this.btnStartBulk.Click += new System.EventHandler(this.BtnStartBulk_Click);

            this.btnCancelBulk = new Button { Text = "Cancel", Location = new Point(198, 138), Width = 90, Height = 32, Enabled = false };
            this.btnCancelBulk.Click += new System.EventHandler(this.BtnCancelBulk_Click);

            this.btnOpenOutputFolder = new Button { Text = "Open Output Folder", Location = new Point(300, 138), Width = 145, Height = 32, Enabled = false };
            this.btnOpenOutputFolder.Click += new System.EventHandler(this.BtnOpenOutputFolder_Click);

            this.btnOpenCompileReport = new Button { Text = "Open Compile Report", Location = new Point(455, 138), Width = 155, Height = 32, Enabled = false };
            this.btnOpenCompileReport.Click += new System.EventHandler(this.BtnOpenCompileReport_Click);

            this.progressBulk = new ProgressBar { Location = new Point(14, 180), Width = 420, Height = 20 };
            this.lblBulkStatus = new Label { Text = "Select input and output folders to begin bulk conversion.", Location = new Point(445, 182), AutoSize = true, ForeColor = Color.DimGray };

            this.pnlBulkTop.Controls.AddRange(new Control[]
            {
                lblBulkInput, txtBulkInputFolder, btnBrowseBulkInput,
                lblBulkOutput, txtBulkOutputFolder, btnBrowseBulkOutput,
                lblBulkProjName, txtBulkProjectName, lblBulkNs, txtBulkNamespace,
                chkBulkPairFiles, chkBulkVcxprojOnly, chkBulkRuntimeHelpers,
                chkBulkGenerateCsproj, chkBulkCompileCheck, chkBulkExternalStubs,
                btnStartBulk, btnCancelBulk, btnOpenOutputFolder, btnOpenCompileReport,
                progressBulk, lblBulkStatus
            });

            var monoFont = new Font("Consolas", 9.25F, FontStyle.Regular);
            this.tabBulkResults = new TabControl { Dock = DockStyle.Fill };
            this.tabBulkLog = new TabPage("Conversion Log");
            this.tabBulkErrors = new TabPage("Compile Errors & Warnings");
            this.tabBulkSummary = new TabPage("Error Summary (By Code)");

            this.txtBulkLog = new TextBox { Dock = DockStyle.Fill, Multiline = true, ScrollBars = ScrollBars.Both, ReadOnly = true, Font = monoFont };
            this.tabBulkLog.Controls.Add(this.txtBulkLog);

            this.pnlErrorFilter = new Panel { Dock = DockStyle.Top, Height = 36, Padding = new Padding(6) };
            this.lblFilterCode = new Label { Text = "Filter by Code:", Location = new Point(8, 10), AutoSize = true };
            this.cmbErrorCodeFilter = new ComboBox { Location = new Point(100, 6), Width = 160, DropDownStyle = ComboBoxStyle.DropDownList };
            this.cmbErrorCodeFilter.SelectedIndexChanged += new System.EventHandler(this.ErrorFilter_Changed);
            this.chkErrorsOnly = new CheckBox { Text = "Errors only (hide warnings)", Location = new Point(280, 9), AutoSize = true, Checked = true };
            this.chkErrorsOnly.CheckedChanged += new System.EventHandler(this.ErrorFilter_Changed);
            this.pnlErrorFilter.Controls.AddRange(new Control[] { lblFilterCode, cmbErrorCodeFilter, chkErrorsOnly });

            this.dgvCompileErrors = new DataGridView
            {
                Dock = DockStyle.Fill,
                ReadOnly = true,
                AllowUserToAddRows = false,
                AllowUserToDeleteRows = false,
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                RowHeadersVisible = false
            };
            this.dgvCompileErrors.Columns.Add("Severity", "Severity");
            this.dgvCompileErrors.Columns.Add("Code", "Code");
            this.dgvCompileErrors.Columns.Add("File", "File");
            this.dgvCompileErrors.Columns.Add("Line", "Line");
            this.dgvCompileErrors.Columns.Add("Col", "Col");
            this.dgvCompileErrors.Columns.Add("Message", "Message");
            this.dgvCompileErrors.Columns["Severity"].FillWeight = 10;
            this.dgvCompileErrors.Columns["Code"].FillWeight = 12;
            this.dgvCompileErrors.Columns["File"].FillWeight = 24;
            this.dgvCompileErrors.Columns["Line"].FillWeight = 8;
            this.dgvCompileErrors.Columns["Col"].FillWeight = 8;
            this.dgvCompileErrors.Columns["Message"].FillWeight = 60;

            this.tabBulkErrors.Controls.Add(this.dgvCompileErrors);
            this.tabBulkErrors.Controls.Add(this.pnlErrorFilter);

            this.txtErrorSummary = new TextBox { Dock = DockStyle.Fill, Multiline = true, ScrollBars = ScrollBars.Both, ReadOnly = true, Font = monoFont };
            this.tabBulkSummary.Controls.Add(this.txtErrorSummary);

            this.tabBulkResults.TabPages.Add(this.tabBulkLog);
            this.tabBulkResults.TabPages.Add(this.tabBulkErrors);
            this.tabBulkResults.TabPages.Add(this.tabBulkSummary);

            this.tabBulk.Controls.Add(this.tabBulkResults);
            this.tabBulk.Controls.Add(this.pnlBulkTop);
        }
    }
}
