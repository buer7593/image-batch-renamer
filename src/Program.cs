using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

namespace ImageBatchRenamer
{
    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            bool createdNew;
            using (var mutex = new Mutex(true, @"Local\ImageBatchRenamer.SingleInstance", out createdNew))
            {
                if (!createdNew)
                {
                    SingleInstanceMessenger.Send(args ?? new string[0]);
                    return;
                }

                var form = new MainForm(args);
                SingleInstanceMessenger.StartServer(form);
                Application.Run(form);
            }
        }
    }

    internal static class SingleInstanceMessenger
    {
        private const string PipeName = "ImageBatchRenamer.SelectedFiles";

        public static bool Send(IEnumerable<string> paths)
        {
            var payload = (paths ?? new string[0]).Where(p => !string.IsNullOrWhiteSpace(p)).ToArray();

            for (var i = 0; i < 50; i++)
            {
                try
                {
                    using (var client = new NamedPipeClientStream(".", PipeName, PipeDirection.Out))
                    {
                        client.Connect(200);
                        using (var writer = new StreamWriter(client, Encoding.UTF8))
                        {
                            foreach (var path in payload)
                            {
                                writer.WriteLine(path);
                            }
                        }
                    }
                    return true;
                }
                catch
                {
                    Thread.Sleep(100);
                }
            }

            return false;
        }

        public static void StartServer(MainForm form)
        {
            var thread = new Thread(() =>
            {
                while (!form.IsDisposed)
                {
                    try
                    {
                        using (var server = new NamedPipeServerStream(PipeName, PipeDirection.In, 20, PipeTransmissionMode.Byte))
                        {
                            server.WaitForConnection();
                            var paths = new List<string>();
                            using (var reader = new StreamReader(server, Encoding.UTF8))
                            {
                                string line;
                                while ((line = reader.ReadLine()) != null)
                                {
                                    if (!string.IsNullOrWhiteSpace(line)) paths.Add(line);
                                }
                            }

                            form.BeginInvoke(new Action(() => form.ReceiveExternalPaths(paths)));
                        }
                    }
                    catch
                    {
                        Thread.Sleep(100);
                    }
                }
            });
            thread.IsBackground = true;
            thread.Start();
        }
    }

    internal sealed class ImageItem
    {
        public string FullPath { get; set; }
        public string DirectoryPath { get; set; }
        public string OldName { get; set; }
        public string NewName { get; set; }
        public string SizeText { get; set; }
        public string Status { get; set; }
    }

    internal sealed class RenamePair
    {
        public string OldPath { get; set; }
        public string NewPath { get; set; }
    }

    internal sealed class MainForm : Form
    {
        private readonly string[] imageExtensions = { ".jpg", ".jpeg", ".png", ".webp", ".bmp", ".gif", ".tif", ".tiff", ".heic", ".avif" };
        private readonly BindingList<ImageItem> images = new BindingList<ImageItem>();
        private readonly List<RenamePair> renameHistory = new List<RenamePair>();
        private string loadedFolder;

        private TextBox folderBox;
        private TextBox prefixBox;
        private NumericUpDown startNumberBox;
        private NumericUpDown digitsBox;
        private TextBox separatorBox;
        private ComboBox originalNameCombo;
        private ComboBox sortCombo;
        private ComboBox extensionCaseCombo;
        private CheckBox recursiveBox;
        private CheckBox dateBox;
        private CheckBox sanitizeBox;
        private DataGridView grid;
        private Label countLabel;
        private Label hintLabel;
        private Label statusLabel;
        private Button undoButton;

        public MainForm(string[] args)
        {
            Text = "图片批量命名工具";
            StartPosition = FormStartPosition.CenterScreen;
            MinimumSize = new Size(1040, 720);
            Size = new Size(1180, 780);
            Font = new Font("Microsoft YaHei UI", 9F);
            BackColor = Color.FromArgb(245, 247, 251);

            BuildUi();
            WireEvents();
            AllowDrop = true;
            DragEnter += OnDragEnter;
            DragDrop += OnDragDrop;
            LoadFromArguments(args);
        }

        private void BuildUi()
        {
            var root = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                RowCount = 3,
                ColumnCount = 1,
                BackColor = Color.FromArgb(245, 247, 251)
            };
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 104));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
            Controls.Add(root);

            var header = new Panel { Dock = DockStyle.Fill, BackColor = Color.FromArgb(15, 23, 42), Padding = new Padding(28, 20, 28, 18) };
            root.Controls.Add(header, 0, 0);

            var title = new Label
            {
                Text = "图片批量命名工具",
                ForeColor = Color.White,
                Font = new Font("Microsoft YaHei UI", 22F, FontStyle.Bold),
                Location = new Point(28, 18),
                AutoSize = true
            };
            header.Controls.Add(title);

            var subtitle = new Label
            {
                Text = "选择指定图片或图片文件夹，设置命名规则，预览无误后再统一重命名。",
                ForeColor = Color.FromArgb(191, 208, 255),
                Font = new Font("Microsoft YaHei UI", 10F),
                Location = new Point(31, 62),
                AutoSize = true
            };
            header.Controls.Add(subtitle);

            countLabel = new Label
            {
                Text = "已载入 0 张图片",
                ForeColor = Color.White,
                Font = new Font("Microsoft YaHei UI", 12F, FontStyle.Bold),
                AutoSize = false,
                TextAlign = ContentAlignment.MiddleCenter,
                BackColor = Color.FromArgb(30, 41, 59),
                Size = new Size(170, 42),
                Anchor = AnchorStyles.Top | AnchorStyles.Right
            };
            countLabel.Location = new Point(header.Width - countLabel.Width - 28, 31);
            countLabel.Resize += delegate { };
            header.Resize += (s, e) => countLabel.Location = new Point(header.Width - countLabel.Width - 28, 31);
            header.Controls.Add(countLabel);

            var body = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 3,
                Padding = new Padding(24),
                BackColor = Color.FromArgb(245, 247, 251)
            };
            body.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 360));
            body.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 18));
            body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            root.Controls.Add(body, 0, 1);

            var left = CreateCard();
            body.Controls.Add(left, 0, 0);

            var leftScroll = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.TopDown,
                WrapContents = false,
                AutoScroll = true,
                Padding = new Padding(18)
            };
            left.Controls.Add(leftScroll);

            AddSectionTitle(leftScroll, "图片来源");
            AddHint(leftScroll, "可选择文件夹，也可多次添加不同文件夹的图片");

            var folderRow = new TableLayoutPanel { Width = 304, Height = 38, ColumnCount = 2 };
            folderRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            folderRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 76));
            folderBox = CreateTextBox();
            folderBox.ReadOnly = true;
            var browseButton = CreateButton("文件夹", false);
            folderRow.Controls.Add(folderBox, 0, 0);
            folderRow.Controls.Add(browseButton, 1, 0);
            leftScroll.Controls.Add(folderRow);

            var fileRow = new FlowLayoutPanel { Width = 304, Height = 42, FlowDirection = FlowDirection.LeftToRight, Margin = new Padding(0, 2, 0, 0) };
            var chooseFilesButton = CreateButton("选择图片", false);
            chooseFilesButton.Size = new Size(94, 36);
            var addFilesButton = CreateButton("添加图片", false);
            addFilesButton.Size = new Size(94, 36);
            var clearButton = CreateButton("清空", false);
            clearButton.Size = new Size(72, 36);
            fileRow.Controls.Add(chooseFilesButton);
            fileRow.Controls.Add(addFilesButton);
            fileRow.Controls.Add(clearButton);
            leftScroll.Controls.Add(fileRow);

            recursiveBox = new CheckBox { Text = "包含子文件夹图片", Width = 300, Height = 32, ForeColor = Color.FromArgb(51, 65, 85) };
            leftScroll.Controls.Add(recursiveBox);

            AddDivider(leftScroll);
            AddSectionTitle(leftScroll, "命名规则");
            AddLabel(leftScroll, "名称前缀");
            prefixBox = CreateTextBox("图片");
            leftScroll.Controls.Add(prefixBox);

            var numberRow = new TableLayoutPanel { Width = 304, Height = 64, ColumnCount = 2 };
            numberRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            numberRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            numberRow.Controls.Add(WrapInput("起始编号", startNumberBox = CreateNumberBox(1, 1, 999999)), 0, 0);
            numberRow.Controls.Add(WrapInput("编号位数", digitsBox = CreateNumberBox(3, 1, 10)), 1, 0);
            leftScroll.Controls.Add(numberRow);

            AddLabel(leftScroll, "分隔符");
            separatorBox = CreateTextBox("-");
            leftScroll.Controls.Add(separatorBox);

            AddLabel(leftScroll, "原文件名");
            originalNameCombo = CreateCombo("不保留", "放在编号后", "放在前缀后");
            leftScroll.Controls.Add(originalNameCombo);

            AddLabel(leftScroll, "排序方式");
            sortCombo = CreateCombo("按文件名", "按修改时间", "按文件大小");
            leftScroll.Controls.Add(sortCombo);

            AddLabel(leftScroll, "扩展名大小写");
            extensionCaseCombo = CreateCombo("保持原样", "小写", "大写");
            extensionCaseCombo.SelectedIndex = 1;
            leftScroll.Controls.Add(extensionCaseCombo);

            dateBox = new CheckBox { Text = "加入今天日期", Width = 300, Height = 30, ForeColor = Color.FromArgb(51, 65, 85) };
            sanitizeBox = new CheckBox { Text = "自动清理非法字符", Width = 300, Height = 30, Checked = true, ForeColor = Color.FromArgb(51, 65, 85) };
            leftScroll.Controls.Add(dateBox);
            leftScroll.Controls.Add(sanitizeBox);

            var actionRow = new FlowLayoutPanel { Width = 304, Height = 48, FlowDirection = FlowDirection.LeftToRight, Margin = new Padding(0, 18, 0, 0) };
            var previewButton = CreateButton("刷新预览", false);
            var renameButton = CreateButton("开始重命名", true);
            actionRow.Controls.Add(previewButton);
            actionRow.Controls.Add(renameButton);
            leftScroll.Controls.Add(actionRow);

            var menuRow = new FlowLayoutPanel { Width = 304, Height = 48, FlowDirection = FlowDirection.LeftToRight };
            var installMenuButton = CreateButton("安装右键菜单", false);
            var uninstallMenuButton = CreateButton("卸载右键菜单", false);
            menuRow.Controls.Add(installMenuButton);
            menuRow.Controls.Add(uninstallMenuButton);
            leftScroll.Controls.Add(menuRow);

            var right = CreateCard();
            body.Controls.Add(right, 2, 0);
            var rightLayout = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 2 };
            rightLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 74));
            rightLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            right.Controls.Add(rightLayout);

            var previewHeader = new Panel { Dock = DockStyle.Fill, Padding = new Padding(18, 14, 18, 10), BackColor = Color.White };
            rightLayout.Controls.Add(previewHeader, 0, 0);

            var previewTitle = new Label
            {
                Text = "重命名预览",
                ForeColor = Color.FromArgb(15, 23, 42),
                Font = new Font("Microsoft YaHei UI", 12F, FontStyle.Bold),
                Location = new Point(18, 12),
                AutoSize = true
            };
            previewHeader.Controls.Add(previewTitle);

            hintLabel = new Label
            {
                Text = "选择或拖入图片后会在这里显示旧文件名和新文件名。",
                ForeColor = Color.FromArgb(100, 116, 139),
                Location = new Point(18, 42),
                AutoSize = true
            };
            previewHeader.Controls.Add(hintLabel);

            undoButton = CreateButton("撤销上次", false);
            undoButton.Enabled = false;
            undoButton.Size = new Size(96, 36);
            var openFolderButton = CreateButton("打开文件夹", false);
            openFolderButton.Size = new Size(106, 36);
            previewHeader.Controls.Add(undoButton);
            previewHeader.Controls.Add(openFolderButton);
            previewHeader.Resize += (s, e) =>
            {
                openFolderButton.Location = new Point(previewHeader.Width - openFolderButton.Width - 18, 19);
                undoButton.Location = new Point(openFolderButton.Left - undoButton.Width - 10, 19);
            };

            grid = new DataGridView
            {
                Dock = DockStyle.Fill,
                AutoGenerateColumns = false,
                DataSource = images,
                AllowUserToAddRows = false,
                AllowUserToDeleteRows = false,
                ReadOnly = true,
                RowHeadersVisible = false,
                BorderStyle = BorderStyle.None,
                BackgroundColor = Color.White,
                GridColor = Color.FromArgb(226, 232, 240),
                SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                MultiSelect = false,
                EnableHeadersVisualStyles = false
            };
            grid.ColumnHeadersDefaultCellStyle.BackColor = Color.FromArgb(248, 250, 252);
            grid.ColumnHeadersDefaultCellStyle.ForeColor = Color.FromArgb(51, 65, 85);
            grid.ColumnHeadersDefaultCellStyle.Font = new Font("Microsoft YaHei UI", 9F, FontStyle.Bold);
            grid.ColumnHeadersHeight = 40;
            grid.RowTemplate.Height = 36;
            grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "旧文件名", DataPropertyName = "OldName", FillWeight = 38, AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill });
            grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "新文件名", DataPropertyName = "NewName", FillWeight = 38, AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill });
            grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "大小", DataPropertyName = "SizeText", Width = 95 });
            grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "状态", DataPropertyName = "Status", Width = 120 });
            rightLayout.Controls.Add(grid, 0, 1);

            statusLabel = new Label
            {
                Text = "准备就绪",
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft,
                Padding = new Padding(24, 0, 0, 0),
                BackColor = Color.FromArgb(238, 242, 247),
                ForeColor = Color.FromArgb(71, 85, 105)
            };
            root.Controls.Add(statusLabel, 0, 2);

            browseButton.Click += (s, e) => ChooseFolder();
            chooseFilesButton.Click += (s, e) => ChooseFiles(false);
            addFilesButton.Click += (s, e) => ChooseFiles(true);
            clearButton.Click += (s, e) => ClearImages();
            previewButton.Click += (s, e) => RefreshPreview();
            renameButton.Click += (s, e) => RenameImages();
            undoButton.Click += (s, e) => UndoLastRename();
            openFolderButton.Click += (s, e) => OpenCurrentFolder();
            installMenuButton.Click += (s, e) => InstallContextMenu(true);
            uninstallMenuButton.Click += (s, e) => InstallContextMenu(false);
        }

        private void WireEvents()
        {
            prefixBox.TextChanged += (s, e) => RefreshPreview();
            separatorBox.TextChanged += (s, e) => RefreshPreview();
            startNumberBox.ValueChanged += (s, e) => RefreshPreview();
            digitsBox.ValueChanged += (s, e) => RefreshPreview();
            originalNameCombo.SelectedIndexChanged += (s, e) => RefreshPreview();
            extensionCaseCombo.SelectedIndexChanged += (s, e) => RefreshPreview();
            dateBox.CheckedChanged += (s, e) => RefreshPreview();
            sanitizeBox.CheckedChanged += (s, e) => RefreshPreview();
            recursiveBox.CheckedChanged += (s, e) => { if (Directory.Exists(loadedFolder)) LoadFolder(loadedFolder); };
            sortCombo.SelectedIndexChanged += (s, e) => ReloadCurrentItems();
        }

        private Panel CreateCard()
        {
            return new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = Color.White,
                Padding = new Padding(0)
            };
        }

        private Button CreateButton(string text, bool primary)
        {
            var button = new Button
            {
                Text = text,
                AutoSize = false,
                Size = new Size(primary ? 116 : 104, 36),
                FlatStyle = FlatStyle.Flat,
                Cursor = Cursors.Hand,
                Font = new Font("Microsoft YaHei UI", 9F, FontStyle.Bold),
                BackColor = primary ? Color.FromArgb(37, 99, 235) : Color.FromArgb(232, 238, 253),
                ForeColor = primary ? Color.White : Color.FromArgb(29, 78, 216),
                Margin = new Padding(0, 0, 10, 0)
            };
            button.FlatAppearance.BorderSize = 0;
            return button;
        }

        private TextBox CreateTextBox(string text = "")
        {
            return new TextBox
            {
                Text = text,
                Width = 304,
                Height = 32,
                BorderStyle = BorderStyle.FixedSingle,
                Margin = new Padding(0, 0, 0, 8)
            };
        }

        private NumericUpDown CreateNumberBox(decimal value, decimal min, decimal max)
        {
            return new NumericUpDown
            {
                Minimum = min,
                Maximum = max,
                Value = value,
                Width = 136,
                Height = 32,
                BorderStyle = BorderStyle.FixedSingle
            };
        }

        private ComboBox CreateCombo(params string[] items)
        {
            var combo = new ComboBox
            {
                Width = 304,
                Height = 32,
                DropDownStyle = ComboBoxStyle.DropDownList,
                Margin = new Padding(0, 0, 0, 8)
            };
            combo.Items.AddRange(items);
            combo.SelectedIndex = 0;
            return combo;
        }

        private Control WrapInput(string label, Control input)
        {
            var panel = new FlowLayoutPanel { Width = 148, Height = 62, FlowDirection = FlowDirection.TopDown, WrapContents = false };
            panel.Controls.Add(new Label { Text = label, Width = 140, Height = 20, ForeColor = Color.FromArgb(71, 85, 105) });
            panel.Controls.Add(input);
            return panel;
        }

        private void AddSectionTitle(FlowLayoutPanel panel, string text)
        {
            panel.Controls.Add(new Label { Text = text, Width = 304, Height = 26, Font = new Font("Microsoft YaHei UI", 12F, FontStyle.Bold), ForeColor = Color.FromArgb(15, 23, 42) });
        }

        private void AddHint(FlowLayoutPanel panel, string text)
        {
            panel.Controls.Add(new Label { Text = text, Width = 304, Height = 24, ForeColor = Color.FromArgb(100, 116, 139) });
        }

        private void AddLabel(FlowLayoutPanel panel, string text)
        {
            panel.Controls.Add(new Label { Text = text, Width = 304, Height = 24, ForeColor = Color.FromArgb(71, 85, 105), Margin = new Padding(0, 8, 0, 0) });
        }

        private void AddDivider(FlowLayoutPanel panel)
        {
            panel.Controls.Add(new Label { BorderStyle = BorderStyle.Fixed3D, Width = 304, Height = 2, Margin = new Padding(0, 12, 0, 12) });
        }

        private void LoadFromArguments(string[] args)
        {
            if (args == null || args.Length == 0) return;

            var first = args[0].Trim('"');
            if (Directory.Exists(first))
            {
                LoadFolder(first);
                return;
            }

            var validFiles = ExpandInputPaths(args).ToList();
            if (validFiles.Count > 0)
            {
                LoadFiles(validFiles, true);
            }
        }

        public void ReceiveExternalPaths(IEnumerable<string> paths)
        {
            var validFiles = ExpandInputPaths(paths).ToList();
            if (validFiles.Count > 0)
            {
                LoadFiles(validFiles, images.Count == 0);
                SetStatus("已追加 " + validFiles.Count + " 张图片。");
            }

            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            Show();
            Activate();
        }

        private IEnumerable<string> ExpandInputPaths(IEnumerable<string> paths)
        {
            foreach (var raw in paths ?? new string[0])
            {
                var path = raw.Trim('"');
                if (Directory.Exists(path))
                {
                    foreach (var file in Directory.GetFiles(path, "*.*", SearchOption.TopDirectoryOnly).Where(IsImageFile))
                    {
                        yield return file;
                    }
                }
                else if (IsImageFile(path))
                {
                    yield return path;
                }
            }
        }

        private bool IsImageFile(string path)
        {
            return File.Exists(path) && imageExtensions.Contains(Path.GetExtension(path).ToLowerInvariant());
        }

        private void ChooseFolder()
        {
            using (var dialog = new FolderBrowserDialog())
            {
                dialog.Description = "选择图片所在文件夹";
                dialog.ShowNewFolderButton = false;
                if (dialog.ShowDialog(this) == DialogResult.OK)
                {
                    LoadFolder(dialog.SelectedPath);
                }
            }
        }

        private void ChooseFiles(bool append)
        {
            using (var dialog = new OpenFileDialog())
            {
                dialog.Title = append ? "添加图片" : "选择要重命名的图片";
                dialog.Filter = "图片文件|*.jpg;*.jpeg;*.png;*.webp;*.bmp;*.gif;*.tif;*.tiff;*.heic;*.avif|所有文件|*.*";
                dialog.Multiselect = true;
                dialog.CheckFileExists = true;
                if (dialog.ShowDialog(this) == DialogResult.OK)
                {
                    LoadFiles(dialog.FileNames, !append);
                }
            }
        }

        private void ClearImages()
        {
            loadedFolder = null;
            folderBox.Text = "";
            images.Clear();
            renameHistory.Clear();
            undoButton.Enabled = false;
            RefreshPreview();
            SetStatus("已清空图片列表。");
        }

        private void OnDragEnter(object sender, DragEventArgs e)
        {
            if (e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                e.Effect = DragDropEffects.Copy;
            }
        }

        private void OnDragDrop(object sender, DragEventArgs e)
        {
            var dropped = e.Data.GetData(DataFormats.FileDrop) as string[];
            if (dropped == null || dropped.Length == 0) return;

            var files = new List<string>();
            foreach (var path in dropped)
            {
                if (Directory.Exists(path))
                {
                    files.AddRange(Directory.GetFiles(path, "*.*", SearchOption.TopDirectoryOnly).Where(IsImageFile));
                }
                else if (IsImageFile(path))
                {
                    files.Add(path);
                }
            }

            if (files.Count > 0)
            {
                LoadFiles(files, images.Count == 0);
            }
        }

        private void LoadFolder(string folder)
        {
            if (!Directory.Exists(folder)) return;
            loadedFolder = folder;
            folderBox.Text = folder;
            var option = recursiveBox.Checked ? SearchOption.AllDirectories : SearchOption.TopDirectoryOnly;
            var files = Directory.GetFiles(folder, "*.*", option).Where(IsImageFile).ToList();
            LoadFiles(files, true, folder);
        }

        private void LoadFiles(IEnumerable<string> files, bool replace, string sourceFolder = null)
        {
            var incoming = files.Where(IsImageFile).ToList();
            if (!replace)
            {
                incoming = images.Select(i => i.FullPath).Concat(incoming).ToList();
            }

            var ordered = incoming
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Select(f => new FileInfo(f))
                .Where(f => f.Exists);
            switch ((string)sortCombo.SelectedItem)
            {
                case "按修改时间":
                    ordered = ordered.OrderBy(f => f.LastWriteTime).ThenBy(f => f.Name);
                    break;
                case "按文件大小":
                    ordered = ordered.OrderBy(f => f.Length).ThenBy(f => f.Name);
                    break;
                default:
                    ordered = ordered.OrderBy(f => f.Name);
                    break;
            }

            images.Clear();
            loadedFolder = sourceFolder;
            foreach (var file in ordered)
            {
                images.Add(new ImageItem
                {
                    FullPath = file.FullName,
                    DirectoryPath = file.DirectoryName,
                    OldName = file.Name,
                    NewName = "",
                    SizeText = FormatFileSize(file.Length),
                    Status = "待预览"
                });
            }

            UpdateSourceText();
            RefreshPreview();
        }

        private void ReloadCurrentItems()
        {
            if (Directory.Exists(loadedFolder))
            {
                LoadFolder(loadedFolder);
            }
            else if (images.Count > 0)
            {
                LoadFiles(images.Select(i => i.FullPath), true);
            }
        }

        private void UpdateSourceText()
        {
            if (Directory.Exists(loadedFolder))
            {
                folderBox.Text = loadedFolder;
                return;
            }

            var folderCount = images.Select(i => i.DirectoryPath).Distinct(StringComparer.OrdinalIgnoreCase).Count();
            if (images.Count == 0)
            {
                folderBox.Text = "";
            }
            else
            {
                folderBox.Text = "已选择 " + images.Count + " 张图片，来自 " + folderCount + " 个文件夹";
            }
        }

        private void RefreshPreview()
        {
            if (images.Count == 0)
            {
                countLabel.Text = "已载入 0 张图片";
                hintLabel.Text = "选择或拖入图片后会在这里显示旧文件名和新文件名。";
                return;
            }

            var prefix = prefixBox.Text;
            var separator = separatorBox.Text;
            var start = (int)startNumberBox.Value;
            var digits = (int)digitsBox.Value;
            var originalMode = (string)originalNameCombo.SelectedItem;
            var extensionMode = (string)extensionCaseCombo.SelectedItem;
            var datePart = dateBox.Checked ? DateTime.Now.ToString("yyyyMMdd") : "";

            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (var i = 0; i < images.Count; i++)
            {
                var item = images[i];
                var oldBase = Path.GetFileNameWithoutExtension(item.OldName);
                var ext = Path.GetExtension(item.OldName);
                if (extensionMode == "小写") ext = ext.ToLowerInvariant();
                if (extensionMode == "大写") ext = ext.ToUpperInvariant();

                var parts = new List<string>();
                if (!string.IsNullOrWhiteSpace(prefix)) parts.Add(prefix);
                if (originalMode == "放在前缀后") parts.Add(oldBase);
                if (!string.IsNullOrWhiteSpace(datePart)) parts.Add(datePart);
                parts.Add((start + i).ToString("D" + digits));
                if (originalMode == "放在编号后") parts.Add(oldBase);

                var baseName = string.Join(separator, parts.Where(p => !string.IsNullOrWhiteSpace(p)));
                if (sanitizeBox.Checked) baseName = SanitizeFileName(baseName);
                if (string.IsNullOrWhiteSpace(baseName)) baseName = "image-" + (start + i).ToString("D" + digits);

                var newName = baseName + ext;
                var target = Path.Combine(item.DirectoryPath, newName);
                var status = "可重命名";
                if (seen.Contains(target))
                {
                    status = "名称重复";
                }
                else if (File.Exists(target) && !string.Equals(target, item.FullPath, StringComparison.OrdinalIgnoreCase))
                {
                    status = "目标已存在";
                }
                else if (string.Equals(newName, item.OldName, StringComparison.Ordinal))
                {
                    status = "无需更改";
                }

                seen.Add(target);
                item.NewName = newName;
                item.Status = status;
            }

            grid.Refresh();
            countLabel.Text = "已载入 " + images.Count + " 张图片";
            var bad = images.Count(i => i.Status == "名称重复" || i.Status == "目标已存在");
            if (bad > 0)
            {
                hintLabel.Text = "发现 " + bad + " 个冲突，请调整命名规则后再执行。";
                SetStatus("预览完成，但存在名称冲突。");
            }
            else
            {
                hintLabel.Text = "预览完成，可以开始重命名。";
                SetStatus("已生成 " + images.Count + " 张图片的新文件名预览。");
            }
        }

        private void RenameImages()
        {
            RefreshPreview();
            if (images.Count == 0)
            {
                MessageBox.Show(this, "请先选择或拖入要重命名的图片。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            if (images.Any(i => i.Status == "名称重复" || i.Status == "目标已存在"))
            {
                MessageBox.Show(this, "当前预览存在名称重复或目标已存在，不能执行重命名。", "需要处理冲突", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            var targets = images.Where(i => i.Status == "可重命名").ToList();
            if (targets.Count == 0)
            {
                MessageBox.Show(this, "没有需要重命名的图片。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            var confirm = MessageBox.Show(this, "确认重命名 " + targets.Count + " 张图片吗？", "确认操作", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (confirm != DialogResult.Yes) return;

            renameHistory.Clear();
            var success = 0;
            foreach (var item in targets)
            {
                var oldPath = item.FullPath;
                var newPath = Path.Combine(item.DirectoryPath, item.NewName);
                try
                {
                    File.Move(oldPath, newPath);
                    renameHistory.Add(new RenamePair { OldPath = oldPath, NewPath = newPath });
                    item.FullPath = newPath;
                    item.OldName = item.NewName;
                    item.Status = "已完成";
                    success++;
                }
                catch
                {
                    item.Status = "失败";
                }
            }

            undoButton.Enabled = renameHistory.Count > 0;
            grid.Refresh();
            SetStatus("完成: 已重命名 " + success + " 张图片。");
            MessageBox.Show(this, "已完成 " + success + " 张图片重命名。", "完成", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        private void UndoLastRename()
        {
            if (renameHistory.Count == 0) return;
            var confirm = MessageBox.Show(this, "确认撤销上一次重命名吗？", "撤销确认", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (confirm != DialogResult.Yes) return;

            var success = 0;
            foreach (var pair in renameHistory.AsEnumerable().Reverse())
            {
                if (File.Exists(pair.NewPath) && !File.Exists(pair.OldPath))
                {
                    try
                    {
                        File.Move(pair.NewPath, pair.OldPath);
                        success++;
                    }
                    catch { }
                }
            }

            renameHistory.Clear();
            undoButton.Enabled = false;
            ReloadCurrentItems();
            SetStatus("已撤销 " + success + " 个文件。");
        }

        private void OpenCurrentFolder()
        {
            if (Directory.Exists(loadedFolder))
            {
                Process.Start("explorer.exe", loadedFolder);
            }
            else if (grid.CurrentRow != null && grid.CurrentRow.DataBoundItem is ImageItem)
            {
                var current = (ImageItem)grid.CurrentRow.DataBoundItem;
                if (!Directory.Exists(current.DirectoryPath)) return;
                Process.Start("explorer.exe", current.DirectoryPath);
            }
            else if (images.Count > 0 && Directory.Exists(images[0].DirectoryPath))
            {
                Process.Start("explorer.exe", images[0].DirectoryPath);
            }
        }

        private void AddCommonRegistryValues(RegistryKey key, string exePath)
        {
            key.SetValue("Icon", exePath);
            key.SetValue("MultiSelectModel", "Player");
        }

        private void SetDefaultValue(RegistryKey key, string value)
        {
            key.SetValue("", value);
        }

        private void SetCommandValue(RegistryKey command, string exePath, string arg)
        {
            command.SetValue("", "\"" + exePath + "\" \"" + arg + "\"");
        }

        private void DeleteMenuKey(string keyPath)
        {
            Registry.CurrentUser.DeleteSubKeyTree(keyPath, false);
        }

        private void WriteMenuKey(string keyPath, string menuText, string exePath, string arg)
        {
            using (var key = Registry.CurrentUser.CreateSubKey(keyPath))
            {
                SetDefaultValue(key, menuText);
                AddCommonRegistryValues(key, exePath);
            }
            using (var command = Registry.CurrentUser.CreateSubKey(keyPath + @"\command"))
            {
                SetCommandValue(command, exePath, arg);
            }
        }

        private void InstallContextMenu(bool install)
        {
            try
            {
                if (install)
                {
                    var exePath = Application.ExecutablePath;
                    WriteMenuKey(@"Software\Classes\Directory\shell\图片批量命名工具", "图片批量命名", exePath, "%1");
                    WriteMenuKey(@"Software\Classes\Directory\Background\shell\图片批量命名工具", "图片批量命名", exePath, "%V");
                    WriteMenuKey(@"Software\Classes\SystemFileAssociations\image\shell\图片批量命名工具", "图片批量命名", exePath, "%1");
                    MessageBox.Show(this, "右键菜单已安装。\n\n可以右键文件夹，或选中图片后右键选择“图片批量命名”。", "完成", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    SetStatus("右键菜单已安装。");
                }
                else
                {
                    DeleteMenuKey(@"Software\Classes\Directory\shell\图片批量命名工具");
                    DeleteMenuKey(@"Software\Classes\Directory\Background\shell\图片批量命名工具");
                    DeleteMenuKey(@"Software\Classes\SystemFileAssociations\image\shell\图片批量命名工具");
                    MessageBox.Show(this, "右键菜单已卸载。", "完成", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    SetStatus("右键菜单已卸载。");
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "操作右键菜单失败：\n" + ex.Message, "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private string FormatFileSize(long bytes)
        {
            if (bytes >= 1024L * 1024 * 1024) return (bytes / 1024d / 1024d / 1024d).ToString("N2") + " GB";
            if (bytes >= 1024L * 1024) return (bytes / 1024d / 1024d).ToString("N2") + " MB";
            if (bytes >= 1024L) return (bytes / 1024d).ToString("N1") + " KB";
            return bytes + " B";
        }

        private string SanitizeFileName(string name)
        {
            foreach (var c in Path.GetInvalidFileNameChars())
            {
                name = name.Replace(c.ToString(), "");
            }
            return Regex.Replace(name, "\\s+", " ").Trim();
        }

        private void SetStatus(string text)
        {
            statusLabel.Text = text;
        }
    }
}
