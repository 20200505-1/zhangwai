using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace PeripheralBattery
{
    /// <summary>v1.0.5：问题反馈对话框——填写描述并附带脱敏日志，一键预填 GitHub Issue，可复制正文或保存完整日志 zip。</summary>
    public sealed class FeedbackDialog : Form
    {
        private const float W = 640f;
        private const float H = 590f;
        private const string AccentHex = "#3B82F6";

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        private readonly Font _fTitle = new Font("Microsoft YaHei UI", 13.2f, FontStyle.Bold, GraphicsUnit.Point);
        private readonly Font _fBody = new Font("Microsoft YaHei UI", 9.8f, FontStyle.Regular, GraphicsUnit.Point);
        private readonly Font _fSmall = new Font("Microsoft YaHei UI", 8.9f, FontStyle.Regular, GraphicsUnit.Point);
        private readonly Font _fLabel = new Font("Microsoft YaHei UI", 9.6f, FontStyle.Bold, GraphicsUnit.Point);
        private readonly Font _fButton = new Font("Microsoft YaHei UI", 9.4f, FontStyle.Bold, GraphicsUnit.Point);

        private readonly TextBox _desc;
        private readonly TextBox _contact;
        private readonly CheckBox _chkLogs;
        private readonly RectangleF _btnPrimary = new RectangleF(24f, 508f, 236f, 40f);
        private readonly RectangleF _btnCopy = new RectangleF(270f, 508f, 116f, 40f);
        private readonly RectangleF _btnSave = new RectangleF(396f, 508f, 122f, 40f);
        private readonly RectangleF _btnCancel = new RectangleF(528f, 508f, 88f, 40f);
        private readonly RectangleF _btnClose = new RectangleF(W - 52f, 16f, 32f, 30f);

        private string _hover = "";
        private string _pressed = "";
        private string _status = "";
        private bool _statusError;
        private bool _dragging;
        private Point _dragOffset;

        public FeedbackDialog()
        {
            Text = "问题反馈";
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            KeyPreview = true;
            ClientSize = new Size((int)W, (int)H);
            BackColor = Color.FromArgb(238, 246, 255);
            Opacity = 0;
            DoubleBuffered = true;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);

            _desc = new TextBox();
            _desc.Multiline = true;
            _desc.BorderStyle = BorderStyle.FixedSingle;
            _desc.BackColor = Color.FromArgb(250, 252, 255);
            _desc.ForeColor = Color.FromArgb(22, 32, 46);
            _desc.Font = new Font("Microsoft YaHei UI", 10f, FontStyle.Regular, GraphicsUnit.Point);
            _desc.MaxLength = 3000;
            _desc.ScrollBars = ScrollBars.Vertical;
            _desc.Location = new Point(24, 108);
            _desc.Size = new Size((int)W - 48, 136);
            _desc.TextChanged += delegate { };
            Controls.Add(_desc);

            _contact = new TextBox();
            _contact.BorderStyle = BorderStyle.FixedSingle;
            _contact.BackColor = Color.FromArgb(250, 252, 255);
            _contact.ForeColor = Color.FromArgb(22, 32, 46);
            _contact.Font = new Font("Microsoft YaHei UI", 10f, FontStyle.Regular, GraphicsUnit.Point);
            _contact.MaxLength = 160;
            _contact.Location = new Point(24, 272);
            _contact.Size = new Size((int)W - 48, 30);
            Controls.Add(_contact);

            _chkLogs = new CheckBox();
            _chkLogs.Text = "附带运行日志与系统诊断信息（便于快速定位问题，自动脱敏）";
            _chkLogs.Font = _fBody;
            _chkLogs.ForeColor = Color.FromArgb(24, 38, 56);
            _chkLogs.BackColor = Color.Transparent;
            _chkLogs.FlatStyle = FlatStyle.Flat;
            _chkLogs.AutoSize = true;
            _chkLogs.Checked = true;
            _chkLogs.Location = new Point(22, 314);
            Controls.Add(_chkLogs);
        }

        public static void Open(IWin32Window owner)
        {
            using (FeedbackDialog dlg = new FeedbackDialog())
            {
                try { if (owner != null) dlg.ShowDialog(owner); else dlg.ShowDialog(); }
                catch { }
            }
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ClassStyle |= 0x20000;
                return cp;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            try
            {
                int pref = 1;
                DwmSetWindowAttribute(Handle, 33, ref pref, sizeof(int));
            }
            catch { }
            try
            {
                using (GraphicsPath gp = GlassUi.Round(new RectangleF(0, 0, Width, Height), 22f))
                    Region = new Region(gp);
            }
            catch { }
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            try { Activate(); _desc.Focus(); } catch { }
            Timer t = new Timer();
            t.Interval = 20;
            t.Tick += delegate
            {
                t.Stop();
                t.Dispose();
                try { if (!IsDisposed) Opacity = 1; } catch { }
            };
            t.Start();
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            try { _fTitle.Dispose(); _fBody.Dispose(); _fSmall.Dispose(); _fLabel.Dispose(); _fButton.Dispose(); }
            catch { }
            base.OnFormClosed(e);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Escape) { Close(); return; }
            if (e.Control && e.KeyCode == Keys.Enter)
            {
                DoPrimary();
                e.Handled = true;
            }
        }

        private string HitTest(Point p)
        {
            if (_btnPrimary.Contains(p)) return "primary";
            if (_btnCopy.Contains(p)) return "copy";
            if (_btnSave.Contains(p)) return "save";
            if (_btnCancel.Contains(p)) return "cancel";
            if (_btnClose.Contains(p)) return "close";
            return "";
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_dragging)
            {
                Point sp = Cursor.Position;
                Location = new Point(sp.X - _dragOffset.X, sp.Y - _dragOffset.Y);
                return;
            }
            string h = HitTest(e.Location);
            if (h != _hover)
            {
                _hover = h;
                Invalidate(new Rectangle(0, 490, (int)W, (int)H - 490), false);
                Invalidate(new Rectangle((int)W - 62, 8, 62, 46), false);
            }
            Cursor = h.Length > 0 ? Cursors.Hand : (e.Y < 70 ? Cursors.SizeAll : Cursors.Default);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_hover.Length > 0)
            {
                _hover = "";
                Invalidate(new Rectangle(0, 490, (int)W, (int)H - 490), false);
                Invalidate(new Rectangle((int)W - 62, 8, 62, 46), false);
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            string h = HitTest(e.Location);
            if (h.Length > 0)
            {
                _pressed = h;
                Invalidate(new Rectangle(0, 490, (int)W, (int)H - 490), false);
                Invalidate(new Rectangle((int)W - 62, 8, 62, 46), false);
                return;
            }
            if (e.Y < 70)
            {
                _dragging = true;
                Point sp = Cursor.Position;
                _dragOffset = new Point(sp.X - Location.X, sp.Y - Location.Y);
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (_dragging) { _dragging = false; Capture = false; return; }
            if (e.Button != MouseButtons.Left) return;
            string hit = HitTest(e.Location);
            string p = _pressed;
            _pressed = "";
            Invalidate();
            if (p.Length == 0 || p != hit) return;
            if (p == "primary") DoPrimary();
            else if (p == "copy") DoCopy();
            else if (p == "save") DoSaveZip();
            else if (p == "cancel" || p == "close") Close();
        }

        private bool RequireDescription()
        {
            if (_desc.Text != null && _desc.Text.Trim().Length >= 2) return true;
            _status = "请先填写问题描述（至少 2 个字），说明遇到的现象和大致操作步骤。";
            _statusError = true;
            Invalidate(new Rectangle(16, 400, (int)W - 32, 88));
            try { _desc.Focus(); } catch { }
            return false;
        }

        private void SetStatus(string text, bool error)
        {
            _status = text ?? "";
            _statusError = error;
            Invalidate(new Rectangle(16, 400, (int)W - 32, 88));
        }

        private void DoPrimary()
        {
            if (!RequireDescription()) return;
            Cursor prev = Cursor;
            try
            {
                Cursor = Cursors.AppStarting;
                Application.DoEvents();
                FeedbackBundle b = FeedbackService.Create(_desc.Text, _contact.Text, _chkLogs.Checked);
                string zip = FeedbackService.SaveZip(b);
                bool copied = false;
                try { Clipboard.SetText(b.Report); copied = true; } catch { }
                string url = FeedbackService.BuildNewIssueUrl(FeedbackService.GitHubNewIssueUrl, b);
                try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
                catch
                {
                    SetStatus("无法自动打开浏览器。反馈内容" + (copied ? "已复制到剪贴板，请粘贴到 " : "请手动复制并前往 ") + FeedbackService.GitHubNewIssueUrl + " 提交。" + (zip.Length > 0 ? "\n完整日志包：" + zip : ""), true);
                    return;
                }
                string msg = (copied ? "已复制脱敏反馈内容，并" : "已") + "打开 GitHub 新建 Issue 页面：确认标题/正文后点击 Submit new issue。";
                if (zip.Length > 0) msg += "\n完整日志包已保存，可将 zip 直接拖入 Issue 附件：" + zip;
                else msg += "\n（日志包保存失败，可点击「保存完整日志包」重试。）";
                SetStatus(msg, zip.Length == 0);
            }
            catch (Exception ex)
            {
                SetStatus("生成反馈失败：" + ex.Message, true);
            }
            finally { try { Cursor = prev ?? Cursors.Default; } catch { } }
        }

        private void DoCopy()
        {
            try
            {
                FeedbackBundle b = FeedbackService.Create(_desc.Text, _contact.Text, _chkLogs.Checked);
                Clipboard.SetText(b.Report);
                SetStatus("已复制" + (_chkLogs.Checked ? "含脱敏日志摘要的" : "") + "反馈内容（" + b.Report.Length + " 字符），可直接粘贴到 Issue、Gitee 或聊天窗口。", false);
            }
            catch (Exception ex) { SetStatus("复制失败：" + ex.Message, true); }
        }

        private void DoSaveZip()
        {
            try
            {
                FeedbackBundle b = FeedbackService.Create(_desc.Text, _contact.Text, _chkLogs.Checked);
                string zip = FeedbackService.SaveZip(b);
                if (zip.Length == 0) { SetStatus("保存日志包失败，请检查 data 目录写入权限。", true); return; }
                SetStatus("完整" + (_chkLogs.Checked ? "脱敏日志包" : "反馈记录") + "已保存（" + b.Files.Count + " 个附加文件）：\n" + zip, false);
                try { Process.Start("explorer.exe", "/select,\"" + zip + "\""); } catch { }
            }
            catch (Exception ex) { SetStatus("保存失败：" + ex.Message, true); }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            RectangleF full = new RectangleF(0, 0, W, H);
            GlassUi.PaintAuroraBackdrop(g, full, null, 0f);
            using (GraphicsPath frame = GlassUi.Round(new RectangleF(0.75f, 0.75f, W - 1.5f, H - 1.5f), 22f))
            using (LinearGradientBrush fb = new LinearGradientBrush(new PointF(0, 0), new PointF(W, H),
                Color.FromArgb(230, 255, 255, 255), Color.FromArgb(108, 255, 255, 255)))
            using (Pen fp = new Pen(fb, 1.5f))
                g.DrawPath(fp, frame);
            using (SolidBrush wash = new SolidBrush(Color.FromArgb(40, 246, 250, 255)))
                g.FillRectangle(wash, 10f, 10f, W - 20f, H - 20f);

            // 顶部图标
            Color accent = GlassUi.Current.Primary;
            Color accent2 = GlassUi.Current.PrimaryDeep;
            RectangleF ic = new RectangleF(24f, 22f, 38f, 38f);
            using (GraphicsPath ip = GlassUi.Round(ic, 12f))
            using (LinearGradientBrush ib = new LinearGradientBrush(ic, Color.FromArgb(245, accent), Color.FromArgb(240, accent2), 60f))
                g.FillPath(ib, ip);
            using (Pen ep = new Pen(Color.FromArgb(220, 255, 255, 255), 1.9f))
            {
                ep.StartCap = LineCap.Round; ep.EndCap = LineCap.Round;
                g.DrawRoundedRectangleSafe(ep, ic.X + 10f, ic.Y + 10f, 18f, 14f, 4f);
                g.DrawLine(ep, ic.X + 15f, ic.Y + 15f, ic.X + 23f, ic.Y + 15f);
                g.DrawLine(ep, ic.X + 15f, ic.Y + 19f, ic.X + 21f, ic.Y + 19f);
            }

            using (SolidBrush tb = new SolidBrush(GlassUi.Ink))
                g.DrawString("问题反馈", _fTitle, tb, new PointF(72f, 17f));
            using (SolidBrush sb = new SolidBrush(Muted))
                g.DrawString("掌外 ZhangwaiHub · 附带脱敏日志，帮我们更快定位问题", _fBody, sb, new PointF(73f, 43f));

            // 关闭按钮
            bool closeHover = _hover == "close";
            bool closeDown = _pressed == "close";
            RectangleF cr = _btnClose;
            if (closeHover || closeDown)
            {
                using (SolidBrush cb = new SolidBrush(closeDown ? Color.FromArgb(70, 220, 38, 38) : Color.FromArgb(42, 225, 29, 72)))
                using (GraphicsPath cp = GlassUi.Round(cr, 10f))
                    g.FillPath(cb, cp);
            }
            using (Pen xp = new Pen(closeHover ? Color.White : Color.FromArgb(255, 71, 85, 105), 1.8f))
            {
                xp.StartCap = LineCap.Round; xp.EndCap = LineCap.Round;
                float cx = cr.X + cr.Width / 2f, cy = cr.Y + cr.Height / 2f;
                g.DrawLine(xp, cx - 5.5f, cy - 5.5f, cx + 5.5f, cy + 5.5f);
                g.DrawLine(xp, cx + 5.5f, cy - 5.5f, cx - 5.5f, cy + 5.5f);
            }

            using (Pen sep = new Pen(Color.FromArgb(95, 255, 255, 255), 1f))
                g.DrawLine(sep, 24f, 76f, W - 24f, 76f);

            using (SolidBrush lb = new SolidBrush(Color.FromArgb(255, 30, 41, 59)))
            {
                g.DrawString("问题描述（必填）", _fLabel, lb, new PointF(24f, 86f));
                g.DrawString("联系方式（选填）", _fLabel, lb, new PointF(24f, 250f));
            }
            using (SolidBrush hintBrush = new SolidBrush(Muted))
                g.DrawString("QQ / 邮箱 / GitHub 账号，方便我们回访", _fSmall, hintBrush, new PointF(148f, 252f));

            // 说明文字
            RectangleF noteRect = new RectangleF(24f, 342f, W - 48f, 58f);
            using (SolidBrush nb = new SolidBrush(Color.FromArgb(245, 51, 65, 85)))
            using (StringFormat nf = new StringFormat())
            {
                nf.Trimming = StringTrimming.EllipsisWord;
                g.DrawString("附带内容：① 软件版本、系统环境、当前任务栏歌词与媒体会话状态；② poll.log 运行日志末尾与关键错误行；③ 崩溃记录及 AirPods 引擎日志。\n日志自动隐藏用户名路径、MAC 地址、序列号与密码/令牌；完整日志包只保存在本机 data\\feedback 目录，是否上传由你决定。",
                    _fSmall, nb, noteRect, nf);
            }

            // 状态提示区域
            RectangleF stRect = new RectangleF(24f, 406f, W - 48f, 70f);
            if (_status.Length > 0)
            {
                Color stBorder = _statusError ? Color.FromArgb(180, 239, 68, 68) : Color.FromArgb(170, 34, 197, 94);
                Color stBg = _statusError ? Color.FromArgb(36, 254, 226, 226) : Color.FromArgb(32, 220, 252, 231);
                using (GraphicsPath sp = GlassUi.Round(stRect, 12f))
                using (SolidBrush sb2 = new SolidBrush(stBg))
                    g.FillPath(sb2, sp);
                using (GraphicsPath sp = GlassUi.Round(stRect, 12f))
                using (Pen spen = new Pen(stBorder, 1f))
                    g.DrawPath(spen, sp);
                using (SolidBrush stb = new SolidBrush(_statusError ? Color.FromArgb(255, 153, 27, 27) : Color.FromArgb(255, 20, 83, 45)))
                using (StringFormat sf = new StringFormat())
                {
                    sf.Trimming = StringTrimming.EllipsisPath;
                    g.DrawString(_status, _fSmall, stb, new RectangleF(stRect.X + 12f, stRect.Y + 9f, stRect.Width - 24f, stRect.Height - 16f), sf);
                }
            }
            else
            {
                using (SolidBrush eb = new SolidBrush(Color.FromArgb(200, 100, 116, 139)))
                    g.DrawString("填写完成后点击「附带日志并提交到 GitHub」：会复制脱敏反馈内容并打开新建 Issue 页面，日志压缩包留存在本机供你拖入附件。", _fSmall, eb, stRect);
            }

            using (Pen sep = new Pen(Color.FromArgb(90, 255, 255, 255), 1f))
                g.DrawLine(sep, 24f, 490f, W - 24f, 490f);

            // 按钮
            DrawGlassButton(g, _btnCopy, "复制反馈内容", _hover == "copy", _pressed == "copy");
            DrawGlassButton(g, _btnSave, "保存完整日志包", _hover == "save", _pressed == "save");
            DrawGlassButton(g, _btnCancel, "取消", _hover == "cancel", _pressed == "cancel");

            // 主按钮（主题色渐变）
            Color c1 = Color.FromArgb(255, accent);
            Color c2 = Color.FromArgb(250, accent2);
            if (_pressed == "primary") { c1 = ControlPaint.Dark(c1, 0.10f); c2 = ControlPaint.Dark(c2, 0.10f); }
            else if (_hover == "primary") { c1 = ControlPaint.Light(c1, 0.08f); c2 = ControlPaint.Light(c2, 0.05f); }
            using (GraphicsPath bp = GlassUi.Round(_btnPrimary, 15f))
            using (LinearGradientBrush bb = new LinearGradientBrush(_btnPrimary, c1, c2, 90f))
            {
                g.FillPath(bb, bp);
                using (SolidBrush glow = new SolidBrush(Color.FromArgb(52, 255, 255, 255)))
                using (GraphicsPath gp = GlassUi.Round(new RectangleF(_btnPrimary.X + 1.5f, _btnPrimary.Y + 1.5f, _btnPrimary.Width - 3f, _btnPrimary.Height * 0.46f), 13f))
                    g.FillPath(glow, gp);
            }
            using (GraphicsPath bp = GlassUi.Round(new RectangleF(_btnPrimary.X + 0.6f, _btnPrimary.Y + 0.6f, _btnPrimary.Width - 1.2f, _btnPrimary.Height - 1.2f), 14.4f))
            using (Pen hp = new Pen(Color.FromArgb(160, 255, 255, 255), 1.1f))
                g.DrawPath(hp, bp);
            using (SolidBrush ob = new SolidBrush(Color.White))
            using (StringFormat cf = new StringFormat())
            {
                cf.Alignment = StringAlignment.Center;
                cf.LineAlignment = StringAlignment.Center;
                cf.Trimming = StringTrimming.EllipsisCharacter;
                cf.FormatFlags = StringFormatFlags.NoWrap;
                g.DrawString("附带日志并提交到 GitHub", _fButton, ob, _btnPrimary, cf);
            }
        }

        private void DrawGlassButton(Graphics g, RectangleF r, string text, bool hover, bool pressed)
        {
            Color top = Color.FromArgb(hover ? (pressed ? 150 : 210) : 175, 255, 255, 255);
            Color bot = Color.FromArgb(hover ? (pressed ? 110 : 175) : 130, 255, 255, 255);
            using (GraphicsPath p = GlassUi.Round(r, 15f))
            using (LinearGradientBrush b = new LinearGradientBrush(r, top, bot, 90f))
                g.FillPath(b, p);
            using (GraphicsPath p = GlassUi.Round(new RectangleF(r.X + 0.5f, r.Y + 0.5f, r.Width - 1f, r.Height - 1f), 14.5f))
            using (Pen pen = new Pen(Color.FromArgb(hover ? (pressed ? 220 : 190) : 150, 255, 255, 255), 1.2f))
                g.DrawPath(pen, p);
            using (SolidBrush tb = new SolidBrush(Color.FromArgb(255, 30, 41, 59)))
            using (StringFormat sf = new StringFormat())
            {
                sf.Alignment = StringAlignment.Center;
                sf.LineAlignment = StringAlignment.Center;
                sf.Trimming = StringTrimming.EllipsisCharacter;
                sf.FormatFlags = StringFormatFlags.NoWrap;
                g.DrawString(text, _fButton, tb, r, sf);
            }
        }

        private static Color Muted { get { return Color.FromArgb(255, 71, 85, 105); } }
    }

    internal static class GdiPlusExtensions
    {
        public static void DrawRoundedRectangleSafe(this Graphics g, Pen pen, float x, float y, float w, float h, float r)
        {
            using (GraphicsPath p = GlassUi.Round(new RectangleF(x, y, w, h), r))
                g.DrawPath(pen, p);
        }
    }
}