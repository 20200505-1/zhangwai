using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace PeripheralBattery
{
    /// <summary>
    /// v18.5 全局页面宿主：设置页 / 设备资料页 / 各类设备设置页统一通过这里呈现。
    /// 任何新增外设页面只要调用 Present(...)，就会自动获得：
    ///   1) 相对当前主界面和触发控件的屏幕位置计算（主界面因新增设备改变高度后自动跟随）；
    ///   2) 同一套 GlassPageMotion 展开 / 收起动画（从触发控件位置由小到大、关闭时缩回原位）；
    ///   3) 单页面切换、主题切换刷新、退出时统一关闭、关闭后回到主界面；
    ///   4) 屏幕工作区自适应（不同分辨率 / 多显示器下自动夹紧到工作区）。
    /// 页面自身不需要再写任何 FormClosing / FormClosed / 动画代码。
    /// </summary>
    public sealed class GlassPageHost
    {
        private readonly Form _main;
        private readonly Action _showMain;
        private readonly Func<bool> _isExiting;
        private readonly List<Form> _pages = new List<Form>();

        public GlassPageHost(Form main, Action showMain, Func<bool> isExiting)
        {
            _main = main;
            _showMain = showMain;
            _isExiting = isExiting;
        }

        public bool IsExiting
        {
            get { return _isExiting != null && _isExiting(); }
        }

        public T Find<T>() where T : Form
        {
            for (int i = 0; i < _pages.Count; i++)
            {
                T p = _pages[i] as T;
                if (p != null && !p.IsDisposed) return p;
            }
            return null;
        }

        public Form Find(Type pageType)
        {
            if (pageType == null) return null;
            for (int i = 0; i < _pages.Count; i++)
            {
                Form p = _pages[i];
                if (p != null && !p.IsDisposed && pageType.IsInstanceOfType(p)) return p;
            }
            return null;
        }

        /// <summary>当前应优先显示的页面：任意已打开且可见的页面优先于主界面。</summary>
        public Form ActivePage
        {
            get
            {
                for (int i = _pages.Count - 1; i >= 0; i--)
                {
                    Form p = _pages[i];
                    if (p != null && !p.IsDisposed && p.Visible) return p;
                }
                return null;
            }
        }

        public void Activate(Form page)
        {
            if (page == null || page.IsDisposed) return;
            try { page.Activate(); page.BringToFront(); } catch { }
        }

        public void InvalidateAll()
        {
            for (int i = 0; i < _pages.Count; i++)
            {
                Form p = _pages[i];
                if (p == null || p.IsDisposed) continue;
                try { p.Invalidate(); } catch { }
            }
        }

        public void CloseAll()
        {
            for (int i = _pages.Count - 1; i >= 0; i--)
            {
                Form p = _pages[i];
                if (p == null || p.IsDisposed) continue;
                try { p.Close(); } catch { }
            }
            _pages.Clear();
        }

        /// <summary>
        /// 统一呈现一个主内容页面。anchor 为触发控件（齿轮 / 设备卡片 / 按钮）的屏幕矩形，
        /// 当前主界面位置与尺寸变化后，新的页面会按最新的主界面自动重新定位。
        /// </summary>
        public void Present(Form page, Rectangle anchor, Action<Form> onClosed)
        {
            if (page == null || page.IsDisposed) return;
            if (!_pages.Contains(page)) _pages.Add(page);

            Rectangle mainBounds;
            try { mainBounds = _main.Bounds; }
            catch { mainBounds = new Rectangle(0, 0, 840, 430); }
            Rectangle wa;
            try { wa = Screen.FromRectangle(mainBounds).WorkingArea; }
            catch { wa = Screen.PrimaryScreen.WorkingArea; }

            // 全局布局适配：设置页与主窗左上对齐；其余页面（任意新增设备页面）以主窗中心展开并自动夹到工作区。
            bool alignMain = page is SettingsForm;
            page.StartPosition = FormStartPosition.Manual;
            page.Bounds = GlassPageMotion.ComputePageBounds(page.Size, mainBounds, wa, alignMain);

            page.FormClosing += delegate(object s, FormClosingEventArgs ce)
            {
                if (IsExiting || GlassPageMotion.IsForced(page)) return;
                if (GlassPageMotion.IsBusy)
                {
                    ce.Cancel = true;
                    return;
                }
                ce.Cancel = true;
                GlassPageMotion.Close(page, anchor,
                    delegate { if (!IsExiting) { try { ShowPrimary(); } catch { } } },
                    delegate { GlassPageMotion.ForceClose(page); });
            };

            page.FormClosed += delegate(object s, FormClosedEventArgs e)
            {
                _pages.Remove(page);
                if (onClosed != null) { try { onClosed(page); } catch { } }
                if (!IsExiting) { try { ShowPrimary(); } catch { } }
                // 页面关闭后释放其缓存与动画快照占用的工作集（短时间内只整理一次）。
                if (!IsExiting) { try { MemoryTidy.Trim(1500); } catch { } }
            };

            GlassPageMotion.Open(page, anchor, delegate
            {
                try { if (_main.Visible) _main.Hide(); } catch { }
                try { page.Show(); page.Activate(); page.BringToFront(); } catch { }
            });
        }

        /// <summary>显示当前活动页面；没有可见页面时恢复到主界面（同一时间只保留一个可见窗口）。</summary>
        public void ShowPrimary()
        {
            Form active = ActivePage;
            if (active != null)
            {
                Activate(active);
                return;
            }
            if (_showMain != null) { try { _showMain(); } catch { } }
        }
    }
}