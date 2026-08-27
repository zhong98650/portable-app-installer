using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;
using AppInstaller.Core;
using AppInstaller.Ui;

namespace AppInstaller
{
    public class MainForm : Form
    {
        private Image _wallpaper;
        private GlassPanel _card;
        private TextBox _txtPackage;
        private TextBox _txtDir;
        private TextBox _txtAssoc;
        private ModernCheckBox _chkShortcut;
        private ModernCheckBox _chkDesktop;
        private ModernCheckBox _chkAutoStart;
        private ModernCheckBox _chkAddToPath;
        private ModernCheckBox _chkMsix;
        private ModernCheckBox _chkUninstall;
        private ModernButton _btnInstall;
        private GlassProgressBar _progress;
        private RichTextBox _txtLog;
        private Label _lblFormat;
        private Label _lblState;

        public MainForm()
        {
            Text = "便携应用安装器";
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
            ClientSize = new Size(860, 640);
            MinimumSize = new Size(790, 610);
            StartPosition = FormStartPosition.CenterScreen;
            Font = new Font("Microsoft YaHei UI", 9.25F);
            AutoScaleMode = AutoScaleMode.Dpi;
            DoubleBuffered = true;
            BackColor = Color.FromArgb(18, 27, 43);
            AllowDrop = true;

            LoadWallpaper();
            BuildUi();
            Resize += (s, e) => LayoutCard();
            DragEnter += MainForm_DragEnter;
            DragDrop += MainForm_DragDrop;
            LayoutCard();

            Rectangle workingArea = Screen.FromControl(this).WorkingArea;
            if (Height > workingArea.Height - 12)
                Height = Math.Max(MinimumSize.Height, workingArea.Height - 12);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _wallpaper?.Dispose();
            base.Dispose(disposing);
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            if (_wallpaper == null)
            {
                using (var brush = new LinearGradientBrush(ClientRectangle,
                    Color.FromArgb(48, 71, 112), Color.FromArgb(20, 30, 50), 90F))
                    e.Graphics.FillRectangle(brush, ClientRectangle);
                return;
            }

            e.Graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
            float scale = Math.Max(ClientSize.Width / (float)_wallpaper.Width,
                ClientSize.Height / (float)_wallpaper.Height);
            int width = (int)Math.Ceiling(_wallpaper.Width * scale);
            int height = (int)Math.Ceiling(_wallpaper.Height * scale);
            int x = (ClientSize.Width - width) / 2;
            int y = (ClientSize.Height - height) / 2;
            e.Graphics.DrawImage(_wallpaper, new Rectangle(x, y, width, height));

            // 提亮壁纸裸露区域，同时保持白色文字的对比度。
            using (var glow = new SolidBrush(Color.FromArgb(24, 178, 207, 255)))
                e.Graphics.FillRectangle(glow, ClientRectangle);
            using (var shade = new LinearGradientBrush(ClientRectangle,
                Color.FromArgb(6, 6, 12, 26), Color.FromArgb(48, 4, 10, 24), 90F))
                e.Graphics.FillRectangle(shade, ClientRectangle);
        }

        private void LoadWallpaper()
        {
            string external = Path.Combine(AppContext.BaseDirectory, "background.jpg");
            try
            {
                if (File.Exists(external))
                {
                    using (var image = Image.FromFile(external))
                        _wallpaper = new Bitmap(image);
                    return;
                }

                using (Stream stream = Assembly.GetExecutingAssembly()
                    .GetManifestResourceStream("AppInstaller.Assets.wallpaper.jpg"))
                {
                    if (stream == null) return;
                    using (var image = Image.FromStream(stream))
                        _wallpaper = new Bitmap(image);
                }
            }
            catch
            {
                _wallpaper = null;
            }
        }

        private void BuildUi()
        {
            _card = new GlassPanel
            {
                FillColor = Color.FromArgb(158, 9, 17, 32),
                BorderColor = Color.FromArgb(62, 255, 255, 255),
                CornerRadius = 22,
                Padding = new Padding(26, 18, 26, 20),
                Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right
            };
            Controls.Add(_card);

            var layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                BackColor = Color.Transparent,
                ColumnCount = 1,
                RowCount = 8,
                Margin = Padding.Empty,
                Padding = Padding.Empty
            };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 62F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 66F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 66F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 88F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 62F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 44F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 14F));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            _card.Controls.Add(layout);

            layout.Controls.Add(BuildHeader(), 0, 0);
            layout.Controls.Add(BuildPathRow("安装包文件", "选择 EXE / MSI / MSIX / ZIP / 7Z / RAR", true,
                out _txtPackage), 0, 1);
            layout.Controls.Add(BuildPathRow("安装到", "默认使用 C:\\Program Files\\应用名", false,
                out _txtDir), 0, 2);
            layout.Controls.Add(BuildOptions(), 0, 3);
            layout.Controls.Add(BuildAssociationRow(), 0, 4);
            layout.Controls.Add(BuildActionRow(), 0, 5);

            _progress = new GlassProgressBar { Dock = DockStyle.Fill, Margin = new Padding(0, 3, 0, 3) };
            layout.Controls.Add(_progress, 0, 6);
            layout.Controls.Add(BuildLog(), 0, 7);
        }

        private Control BuildHeader()
        {
            var panel = TransparentPanel();
            var title = new Label
            {
                Text = "便携应用安装器",
                AutoSize = true,
                Location = new Point(0, 0),
                Font = new Font("Microsoft YaHei UI", 18F, FontStyle.Bold),
                ForeColor = Color.White,
                BackColor = Color.Transparent
            };
            var subtitle = new Label
            {
                Text = "自动匹配解包结构，并补齐 MSIX、PATH、快捷方式与自启动配置",
                AutoSize = true,
                Location = new Point(2, 37),
                ForeColor = Color.FromArgb(198, 219, 239),
                BackColor = Color.Transparent
            };
            _lblFormat = new Label
            {
                Text = "拖入安装包也可以",
                Size = new Size(210, 26),
                TextAlign = ContentAlignment.MiddleRight,
                ForeColor = Color.FromArgb(190, 214, 236),
                BackColor = Color.Transparent,
                Anchor = AnchorStyles.Top | AnchorStyles.Right
            };
            panel.Controls.Add(title);
            panel.Controls.Add(subtitle);
            panel.Controls.Add(_lblFormat);
            panel.Resize += (s, e) => _lblFormat.Location = new Point(Math.Max(0, panel.Width - _lblFormat.Width), 6);
            return panel;
        }

        private Control BuildPathRow(string labelText, string placeholder, bool package, out TextBox editor)
        {
            var panel = TransparentPanel();
            var label = CreateLabel(labelText, 0, 2);
            var field = new GlassTextField
            {
                Location = new Point(0, 25),
                Height = 36,
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
            };
            field.Editor.ReadOnly = package;
            field.Editor.PlaceholderText = placeholder;
            editor = field.Editor;

            var browse = CreateButton(package ? "浏览..." : "选择...", false);
            browse.Size = new Size(92, 36);
            browse.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            browse.Click += (s, e) => { if (package) BrowsePackage(); else BrowseDirectory(); };

            panel.Controls.Add(label);
            panel.Controls.Add(field);
            panel.Controls.Add(browse);
            panel.Resize += (s, e) =>
            {
                browse.Location = new Point(Math.Max(0, panel.Width - browse.Width), 25);
                field.Width = Math.Max(80, panel.Width - browse.Width - 10);
            };
            return panel;
        }

        private Control BuildOptions()
        {
            var panel = TransparentPanel();
            panel.Controls.Add(CreateLabel("安装后配置", 0, 2));
            var flow = new FlowLayoutPanel
            {
                Location = new Point(0, 24),
                Height = 60,
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                BackColor = Color.Transparent,
                WrapContents = true,
                Margin = Padding.Empty,
                Padding = Padding.Empty
            };
            panel.Controls.Add(flow);

            _chkShortcut = CreateCheck("开始菜单快捷方式", true);
            _chkDesktop = CreateCheck("桌面快捷方式", true);
            _chkAutoStart = CreateCheck("开机自启动", false);
            _chkAddToPath = CreateCheck("添加主程序目录到 PATH", false);
            _chkMsix = CreateCheck("安装随包 MSIX / AppX", true);
            _chkUninstall = CreateCheck("创建卸载入口", true);
            flow.Controls.AddRange(new Control[]
            {
                _chkShortcut, _chkDesktop, _chkAutoStart,
                _chkAddToPath, _chkMsix, _chkUninstall
            });
            panel.Resize += (s, e) =>
            {
                flow.Width = panel.Width;
                int itemWidth = Math.Max(180, (flow.ClientSize.Width - 12) / 3);
                foreach (Control control in flow.Controls) control.Width = itemWidth;
            };
            return panel;
        }

        private Control BuildAssociationRow()
        {
            var panel = TransparentPanel();
            panel.Controls.Add(CreateLabel("文件关联（可选，逗号分隔，例如 .txt, .md）", 0, 2));
            var field = new GlassTextField
            {
                Location = new Point(0, 25),
                Height = 36,
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
            };
            field.Editor.PlaceholderText = ".abc, .xyz";
            _txtAssoc = field.Editor;
            panel.Controls.Add(field);
            panel.Resize += (s, e) => field.Width = panel.Width;
            return panel;
        }

        private Control BuildActionRow()
        {
            var panel = TransparentPanel();
            _btnInstall = CreateButton("开始安装", true);
            _btnInstall.Size = new Size(154, 40);
            _btnInstall.Font = new Font(Font.FontFamily, 10.5F, FontStyle.Bold);
            _btnInstall.Click += async (s, e) => await InstallAsync();

            _lblState = new Label
            {
                Text = "准备就绪",
                AutoSize = false,
                Size = new Size(360, 40),
                TextAlign = ContentAlignment.MiddleRight,
                ForeColor = Color.FromArgb(190, 214, 236),
                BackColor = Color.Transparent,
                Anchor = AnchorStyles.Top | AnchorStyles.Right
            };
            panel.Controls.Add(_btnInstall);
            panel.Controls.Add(_lblState);
            panel.Resize += (s, e) => _lblState.Location = new Point(Math.Max(164, panel.Width - _lblState.Width), 0);
            return panel;
        }

        private Control BuildLog()
        {
            var wrap = new GlassPanel
            {
                Dock = DockStyle.Fill,
                Margin = new Padding(0, 4, 0, 0),
                Padding = new Padding(10, 8, 7, 8),
                CornerRadius = 12,
                FillColor = Color.FromArgb(98, 6, 13, 26),
                BorderColor = Color.FromArgb(50, 255, 255, 255)
            };
            _txtLog = new RichTextBox
            {
                Dock = DockStyle.Fill,
                ReadOnly = true,
                BorderStyle = BorderStyle.None,
                BackColor = Color.FromArgb(27, 34, 50),
                ForeColor = Color.FromArgb(220, 229, 242),
                Font = new Font("Consolas", 8.75F),
                ScrollBars = RichTextBoxScrollBars.Vertical,
                DetectUrls = false
            };
            wrap.Controls.Add(_txtLog);
            return wrap;
        }

        private void LayoutCard()
        {
            if (_card == null) return;
            const int horizontalMargin = 26;
            const int verticalMargin = 20;
            _card.SetBounds(horizontalMargin, verticalMargin,
                Math.Max(1, ClientSize.Width - horizontalMargin * 2),
                Math.Max(1, ClientSize.Height - verticalMargin * 2));
        }

        private void BrowsePackage()
        {
            using (var dialog = new OpenFileDialog
            {
                Filter = "支持的安装包|*.exe;*.msi;*.msix;*.appx;*.msixbundle;*.appxbundle;*.zip;*.7z;*.rar|所有文件|*.*",
                CheckFileExists = true,
                Title = "选择要安装或解包的程序"
            })
            {
                if (dialog.ShowDialog(this) == DialogResult.OK)
                    SelectPackage(dialog.FileName);
            }
        }

        private void BrowseDirectory()
        {
            using (var dialog = new FolderBrowserDialog
            {
                SelectedPath = _txtDir.Text,
                Description = "选择独立的应用安装目录",
                ShowNewFolderButton = true
            })
            {
                if (dialog.ShowDialog(this) == DialogResult.OK)
                    _txtDir.Text = dialog.SelectedPath;
            }
        }

        private void SelectPackage(string path)
        {
            if (!File.Exists(path)) return;
            _txtPackage.Text = path;
            string appName = SuggestedDirectoryName(path);
            _txtDir.Text = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), appName);
            InstallerFormat format = FormatDetector.Detect(path);
            _lblFormat.Text = "已识别 · " + FriendlyFormat(format);
        }

        private async Task InstallAsync()
        {
            if (!File.Exists(_txtPackage.Text))
            {
                MessageBox.Show(this, "请先选择有效的安装包文件。", "缺少安装包",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            if (string.IsNullOrWhiteSpace(_txtDir.Text))
            {
                MessageBox.Show(this, "请选择一个独立的应用安装目录。", "缺少安装目录",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            if (Directory.Exists(_txtDir.Text) && Directory.EnumerateFileSystemEntries(_txtDir.Text).Any())
            {
                DialogResult answer = MessageBox.Show(this,
                    "目标目录已经包含文件。继续会覆盖同名文件，但不会删除其他文件。是否继续？",
                    "确认覆盖", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                if (answer != DialogResult.Yes) return;
            }

            List<string> associations;
            try { associations = ParseAssociations(_txtAssoc.Text, _txtPackage.Text); }
            catch (ArgumentException ex)
            {
                MessageBox.Show(this, ex.Message, "文件关联格式不正确",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            var options = new InstallOptions
            {
                PackagePath = _txtPackage.Text,
                InstallDir = _txtDir.Text,
                CreateShortcut = _chkShortcut.Checked,
                CreateDesktopShortcut = _chkDesktop.Checked,
                AutoStart = _chkAutoStart.Checked,
                AddToPath = _chkAddToPath.Checked,
                InstallMsixComponents = _chkMsix.Checked,
                CreateUninstallEntry = _chkUninstall.Checked,
                FileAssociations = associations.ToArray()
            };

            _btnInstall.Enabled = false;
            _progress.Value = 0;
            _txtLog.Clear();
            _lblState.Text = "正在处理，请不要关闭窗口";
            try
            {
                var installer = new InstallerOrchestrator(Log, SetProgress);
                await Task.Run(() => installer.Install(options));
                SetProgress(100);
                _lblState.Text = "安装完成";
                MessageBox.Show(this, "应用与所选系统配置已经安装完成。", "完成",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                Log("错误：" + ex.Message);
                _lblState.Text = "安装未完成";
                MessageBox.Show(this, "安装未完成：\r\n" + ex.Message, "安装错误",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                _btnInstall.Enabled = true;
            }
        }

        private void Log(string message)
        {
            if (IsDisposed) return;
            if (InvokeRequired)
            {
                BeginInvoke(new Action<string>(Log), message);
                return;
            }
            _txtLog.AppendText("[" + DateTime.Now.ToString("HH:mm:ss") + "] " + message + Environment.NewLine);
            _txtLog.SelectionStart = _txtLog.TextLength;
            _txtLog.ScrollToCaret();
        }

        private void SetProgress(int value)
        {
            if (IsDisposed) return;
            if (InvokeRequired)
            {
                BeginInvoke(new Action<int>(SetProgress), value);
                return;
            }
            _progress.Value = value;
        }

        private void MainForm_DragEnter(object sender, DragEventArgs e)
        {
            if (e.Data?.GetDataPresent(DataFormats.FileDrop) == true)
                e.Effect = DragDropEffects.Copy;
        }

        private void MainForm_DragDrop(object sender, DragEventArgs e)
        {
            string[] files = e.Data?.GetData(DataFormats.FileDrop) as string[];
            if (files?.Length > 0) SelectPackage(files[0]);
        }

        private static List<string> ParseAssociations(string input, string packagePath)
        {
            var result = new List<string>();
            if (string.IsNullOrWhiteSpace(input)) return result;
            string progId = Regex.Replace(Path.GetFileNameWithoutExtension(packagePath), @"[^A-Za-z0-9_]", "") + ".Document";
            foreach (string part in input.Split(new[] { ',', '，', ';', '；' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string extension = part.Trim();
                if (!extension.StartsWith(".")) extension = "." + extension;
                if (!Regex.IsMatch(extension, @"^\.[A-Za-z0-9_-]{1,18}$"))
                    throw new ArgumentException("扩展名“" + extension + "”无效，请使用类似 .txt 的格式。");
                result.Add(extension + "|" + progId);
            }
            return result;
        }

        private static string SuggestedDirectoryName(string path)
        {
            string name = Path.GetFileNameWithoutExtension(path);
            name = Regex.Replace(name, @"(?i)([-_. ]?(setup|installer|install|portable|win32|win64|x86|x64))+$", "");
            name = Regex.Replace(name, @"[-_. ]?v?\d+(\.\d+){1,4}$", "");
            foreach (char invalid in Path.GetInvalidFileNameChars()) name = name.Replace(invalid, '_');
            name = name.Trim(' ', '.', '-', '_');
            return string.IsNullOrWhiteSpace(name) ? "PortableApp" : name;
        }

        private static string FriendlyFormat(InstallerFormat format)
        {
            switch (format)
            {
                case InstallerFormat.Nsis: return "NSIS";
                case InstallerFormat.InnoSetup: return "Inno Setup";
                case InstallerFormat.Squirrel: return "Squirrel / Electron";
                case InstallerFormat.Msi: return "MSI";
                case InstallerFormat.Msix: return "MSIX / AppX";
                case InstallerFormat.Zip: return "ZIP";
                case InstallerFormat.SevenZip: return "7z / 自解压";
                case InstallerFormat.Rar: return "RAR";
                case InstallerFormat.Executable: return "Windows EXE";
                default: return "未知格式";
            }
        }

        private static Panel TransparentPanel() => new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = Color.Transparent,
            Margin = Padding.Empty
        };

        private static Label CreateLabel(string text, int x, int y) => new Label
        {
            Text = text,
            AutoSize = true,
            Location = new Point(x, y),
            ForeColor = Color.FromArgb(226, 235, 246),
            BackColor = Color.Transparent
        };

        private ModernCheckBox CreateCheck(string text, bool isChecked) => new ModernCheckBox
        {
            Text = text,
            Checked = isChecked,
            Width = 230,
            Height = 28,
            Margin = new Padding(0, 0, 4, 0),
            Font = Font
        };

        private ModernButton CreateButton(string text, bool accent)
        {
            var button = new ModernButton { Text = text, Font = Font };
            if (accent)
            {
                button.NormalColor = Color.FromArgb(67, 110, 223);
                button.HoverColor = Color.FromArgb(87, 132, 242);
                button.PressedColor = Color.FromArgb(53, 100, 213);
            }
            return button;
        }
    }
}
