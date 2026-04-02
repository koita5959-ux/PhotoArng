using SixLabors.ImageSharp.Formats.Png;
using SixLabors.ImageSharp.PixelFormats;

namespace MonitorViewer;

public class ImageCard : Panel
{
    private static readonly Color HighConfidenceColor = Color.FromArgb(230, 255, 230);
    private static readonly Color MedConfidenceColor = Color.White;
    private static readonly Color LowConfidenceColor = Color.FromArgb(255, 255, 220);

    public string FileName { get; }
    public string PredictedCategory { get; }
    public float Confidence { get; }
    public int OnnxClassIndex { get; }
    public string OnnxClassName { get; }
    public double TotalTimeMs { get; }
    public double TimeColorMs { get; }
    public double TimeBrightnessMs { get; }
    public double TimeCropMs { get; }
    public double TimeOnnxMs { get; }
    public string TrimmingMethod { get; }
    public int ScalePercent { get; }
    public bool IsNg { get; private set; }

    private readonly PictureBox _pictureBox;
    private readonly Label _lblCategory;
    private readonly Label _lblConfidence;
    private readonly Label _lblFileName;
    private readonly Button _btnNg;
    private readonly Label _lblNgText;

    public event EventHandler? NgChanged;

    public ImageCard(string imagePath, string category, float confidence,
                     int onnxClassIndex, string onnxClassName, double totalTimeMs,
                     double timeColorMs, double timeBrightnessMs, double timeCropMs, double timeOnnxMs,
                     string trimmingMethod = "D", int scalePercent = 50)
    {
        FileName = Path.GetFileName(imagePath);
        PredictedCategory = category;
        TrimmingMethod = trimmingMethod;
        ScalePercent = scalePercent;
        TimeColorMs = timeColorMs;
        TimeBrightnessMs = timeBrightnessMs;
        TimeCropMs = timeCropMs;
        TimeOnnxMs = timeOnnxMs;
        Confidence = confidence;
        OnnxClassIndex = onnxClassIndex;
        OnnxClassName = onnxClassName;
        TotalTimeMs = totalTimeMs;

        Size = new Size(220, 340);
        BorderStyle = BorderStyle.FixedSingle;
        Margin = new Padding(6);
        BackColor = confidence >= 0.7f ? HighConfidenceColor
                  : confidence >= 0.4f ? MedConfidenceColor
                  : LowConfidenceColor;

        // PictureBox
        _pictureBox = new PictureBox
        {
            Location = new Point(10, 8),
            Size = new Size(200, 200),
            SizeMode = PictureBoxSizeMode.Zoom,
            BorderStyle = BorderStyle.FixedSingle
        };
        LoadThumbnail(imagePath);

        // Category label
        _lblCategory = new Label
        {
            Text = category,
            Font = new Font(Font.FontFamily, 12f, FontStyle.Bold),
            TextAlign = ContentAlignment.MiddleCenter,
            Location = new Point(10, 214),
            Size = new Size(200, 24),
            AutoEllipsis = true
        };

        // Confidence label
        _lblConfidence = new Label
        {
            Text = $"信頼度: {confidence:F3}",
            Font = new Font(Font.FontFamily, 9f),
            TextAlign = ContentAlignment.MiddleCenter,
            Location = new Point(10, 240),
            Size = new Size(200, 20)
        };

        // FileName label
        _lblFileName = new Label
        {
            Text = FileName,
            Font = new Font(Font.FontFamily, 8f),
            ForeColor = Color.DimGray,
            TextAlign = ContentAlignment.MiddleCenter,
            Location = new Point(10, 262),
            Size = new Size(200, 18),
            AutoEllipsis = true
        };

        // NG circle toggle button (owner-drawn)
        _btnNg = new Button
        {
            Location = new Point(75, 286),
            Size = new Size(40, 40),
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.Transparent,
            Cursor = Cursors.Hand,
            TabStop = false
        };
        _btnNg.FlatAppearance.BorderSize = 0;
        _btnNg.FlatAppearance.MouseOverBackColor = Color.Transparent;
        _btnNg.FlatAppearance.MouseDownBackColor = Color.Transparent;
        _btnNg.Paint += BtnNg_Paint;
        _btnNg.Click += BtnNg_Click;

        // NG text label (shown only when NG is active)
        _lblNgText = new Label
        {
            Text = "NG",
            Font = new Font(Font.FontFamily, 9f, FontStyle.Bold),
            ForeColor = Color.Red,
            Location = new Point(118, 296),
            Size = new Size(30, 20),
            Visible = false
        };

        Controls.Add(_pictureBox);
        Controls.Add(_lblCategory);
        Controls.Add(_lblConfidence);
        Controls.Add(_lblFileName);
        Controls.Add(_btnNg);
        Controls.Add(_lblNgText);
    }

    private void BtnNg_Click(object? sender, EventArgs e)
    {
        IsNg = !IsNg;
        _lblNgText.Visible = IsNg;
        _btnNg.Invalidate();
        NgChanged?.Invoke(this, EventArgs.Empty);
    }

    private void BtnNg_Paint(object? sender, PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;

        int pad = 4;
        var rect = new Rectangle(pad, pad, _btnNg.Width - pad * 2, _btnNg.Height - pad * 2);

        if (IsNg)
        {
            // Red filled circle
            using var brush = new SolidBrush(Color.FromArgb(220, 40, 40));
            g.FillEllipse(brush, rect);
        }
        else
        {
            // Gray outlined circle
            using var pen = new Pen(Color.FromArgb(180, 180, 180), 2.5f);
            g.DrawEllipse(pen, rect);
        }
    }

    private void LoadThumbnail(string imagePath)
    {
        try
        {
            if (File.Exists(imagePath))
            {
                var ext = Path.GetExtension(imagePath).ToLowerInvariant();
                if (ext == ".webp")
                {
                    // WebP is unsupported by GDI+; convert via ImageSharp
                    using var img = SixLabors.ImageSharp.Image.Load<Rgba32>(imagePath);
                    using var ms = new MemoryStream();
                    img.Save(ms, new PngEncoder());
                    ms.Position = 0;
                    var original = System.Drawing.Image.FromStream(ms);
                    _pictureBox.Image = original.GetThumbnailImage(200, 200, () => false, IntPtr.Zero);
                    original.Dispose();
                }
                else
                {
                    // JPG/PNG/etc. — use GDI+ directly (faster)
                    using var stream = new FileStream(imagePath, FileMode.Open, FileAccess.Read, FileShare.Read);
                    var original = System.Drawing.Image.FromStream(stream);
                    _pictureBox.Image = original.GetThumbnailImage(200, 200, () => false, IntPtr.Zero);
                    original.Dispose();
                }
            }
            else
            {
                var bmp = new Bitmap(200, 200);
                using (var g = Graphics.FromImage(bmp))
                {
                    g.Clear(Color.LightGray);
                    g.DrawString("画像なし", Font, Brushes.Gray, 70, 90);
                }
                _pictureBox.Image = bmp;
            }
        }
        catch
        {
            var bmp = new Bitmap(200, 200);
            using (var g = Graphics.FromImage(bmp))
                g.Clear(Color.LightCoral);
            _pictureBox.Image = bmp;
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _pictureBox.Image?.Dispose();
            _pictureBox.Dispose();
        }
        base.Dispose(disposing);
    }
}
