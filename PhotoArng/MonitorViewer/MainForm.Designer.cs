namespace MonitorViewer;

partial class MainForm
{
    private System.ComponentModel.IContainer components = null;

    protected override void Dispose(bool disposing)
    {
        if (disposing && (components != null))
            components.Dispose();
        base.Dispose(disposing);
    }

    private void InitializeComponent()
    {
        this.lblFolder = new Label();
        this.txtFolder = new TextBox();
        this.btnSelectFolder = new Button();
        this.btnRunClassification = new Button();
        this.progressBar = new ProgressBar();
        this.lblProgress = new Label();
        this.lblMonitor = new Label();
        this.txtMonitorName = new TextBox();
        this.btnExportCsv = new Button();
        this.lblNgCount = new Label();
        this.flowCards = new FlowLayoutPanel();
        this.statusStrip = new StatusStrip();
        this.statusLabel = new ToolStripStatusLabel();

        this.statusStrip.SuspendLayout();
        this.SuspendLayout();

        // lblFolder
        this.lblFolder.AutoSize = true;
        this.lblFolder.Location = new Point(12, 15);
        this.lblFolder.Text = "フォルダ:";

        // txtFolder
        this.txtFolder.Location = new Point(75, 12);
        this.txtFolder.Size = new Size(550, 23);
        this.txtFolder.ReadOnly = true;
        this.txtFolder.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;

        // btnSelectFolder
        this.btnSelectFolder.Location = new Point(635, 11);
        this.btnSelectFolder.Size = new Size(70, 25);
        this.btnSelectFolder.Text = "選択";
        this.btnSelectFolder.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        this.btnSelectFolder.Click += new EventHandler(this.BtnSelectFolder_Click);

        // btnRunClassification
        this.btnRunClassification.Location = new Point(12, 45);
        this.btnRunClassification.Size = new Size(80, 28);
        this.btnRunClassification.Text = "判定実行";
        this.btnRunClassification.Enabled = false;
        this.btnRunClassification.Click += new EventHandler(this.BtnRunClassification_Click);

        // progressBar
        this.progressBar.Location = new Point(100, 48);
        this.progressBar.Size = new Size(400, 22);

        // lblProgress
        this.lblProgress.AutoSize = true;
        this.lblProgress.Location = new Point(510, 50);
        this.lblProgress.Text = "";

        // lblMonitor
        this.lblMonitor.AutoSize = true;
        this.lblMonitor.Location = new Point(12, 82);
        this.lblMonitor.Text = "モニター名:";

        // txtMonitorName
        this.txtMonitorName.Location = new Point(85, 79);
        this.txtMonitorName.Size = new Size(120, 23);

        // btnExportCsv
        this.btnExportCsv.Location = new Point(215, 78);
        this.btnExportCsv.Size = new Size(80, 25);
        this.btnExportCsv.Text = "CSV出力";
        this.btnExportCsv.Enabled = false;
        this.btnExportCsv.Click += new EventHandler(this.BtnExportCsv_Click);

        // lblNgCount
        this.lblNgCount.AutoSize = true;
        this.lblNgCount.Location = new Point(305, 82);
        this.lblNgCount.Text = "";

        // flowCards
        this.flowCards.Location = new Point(12, 110);
        this.flowCards.Size = new Size(690, 440);
        this.flowCards.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
        this.flowCards.FlowDirection = FlowDirection.LeftToRight;
        this.flowCards.WrapContents = true;
        this.flowCards.AutoScroll = true;
        this.flowCards.Padding = new Padding(4);
        this.flowCards.BackColor = Color.FromArgb(245, 245, 245);

        // statusStrip
        this.statusStrip.Items.AddRange(new ToolStripItem[] { this.statusLabel });

        // statusLabel
        this.statusLabel.Text = "準備完了";

        // MainForm
        this.AutoScaleDimensions = new SizeF(7F, 15F);
        this.AutoScaleMode = AutoScaleMode.Font;
        this.ClientSize = new Size(720, 580);
        this.Controls.Add(this.lblFolder);
        this.Controls.Add(this.txtFolder);
        this.Controls.Add(this.btnSelectFolder);
        this.Controls.Add(this.btnRunClassification);
        this.Controls.Add(this.progressBar);
        this.Controls.Add(this.lblProgress);
        this.Controls.Add(this.lblMonitor);
        this.Controls.Add(this.txtMonitorName);
        this.Controls.Add(this.btnExportCsv);
        this.Controls.Add(this.lblNgCount);
        this.Controls.Add(this.flowCards);
        this.Controls.Add(this.statusStrip);
        this.MinimumSize = new Size(600, 450);
        this.Text = "PhotoArng モニター評価";

        this.statusStrip.ResumeLayout(false);
        this.statusStrip.PerformLayout();
        this.ResumeLayout(false);
        this.PerformLayout();
    }

    private Label lblFolder;
    private TextBox txtFolder;
    private Button btnSelectFolder;
    private Button btnRunClassification;
    private ProgressBar progressBar;
    private Label lblProgress;
    private Label lblMonitor;
    private TextBox txtMonitorName;
    private Button btnExportCsv;
    private Label lblNgCount;
    private FlowLayoutPanel flowCards;
    private StatusStrip statusStrip;
    private ToolStripStatusLabel statusLabel;
}
