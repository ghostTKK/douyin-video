using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace Yingji
{
    internal sealed partial class MainWindow
    {
        private sealed class SpeechDialog : FramedForm
        {
            public SpeechDialog() : base(22)
            {
                Text = "转写设置";
                Font = Face(14);
                AutoScaleMode = AutoScaleMode.None;
                BackColor = Color.White;
                ClientSize = new Size(540, 382);
                StartPosition = FormStartPosition.CenterParent;
                ShowInTaskbar = false;
                DoubleBuffered = true;
            }

            protected override void WndProc(ref Message message)
            {
                if (message.Msg == WmNcHitTest)
                {
                    long coords = message.LParam.ToInt64();
                    var point = PointToClient(new Point((short)coords, (short)(coords >> 16)));
                    if (point.Y < 59) { message.Result = (IntPtr)HtCaption; return; }
                }
                base.WndProc(ref message);
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics;
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                using (var title = Face(19, true))
                    TextRenderer.DrawText(g, Text, title, new Rectangle(0, 7, Width, 48), Ink, CenterText);
                using (var stroke = new Pen(Hairline)) g.DrawLine(stroke, 24, 61, Width - 24, 61);
            }
        }

        internal FramedForm CreateSpeechDialog()
        {
            var dialog = new SpeechDialog();
            CaptionLabel(dialog, "语音模型", 24, 72, 180, 28, 14, true);
            var models = new TextBox();
            Field(dialog, models, "模型名称或本地目录", 24, 145, 492, "选择目录", () => {
                using (var picker = new FolderBrowserDialog { Description = "选择已安装的本地语音模型" })
                {
                    if (Directory.Exists(paths.Model)) picker.SelectedPath = paths.Model;
                    if (picker.ShowDialog(dialog) == DialogResult.OK) models.Text = picker.SelectedPath;
                }
            });
            var choices = new ActionButton[4];
            string[] names = { "tiny", "small", "medium", "large-v3" };
            for (int i = 0; i < names.Length; i++)
            {
                string name = names[i];
                choices[i] = (ActionButton)ButtonFor(dialog, name, 24 + i * 124, 103, 120,
                    () => models.Text = name, Appearance.Neutral, Symbol.None,
                    AnchorStyles.Left | AnchorStyles.Top, 34);
            }
            models.TextChanged += (s, e) => {
                foreach (var choice in choices)
                    choice.Style = choice.Text == models.Text.Trim() ? Appearance.Filled : Appearance.Neutral;
            };
            string current = Path.GetFileName(paths.Model);
            models.Text = paths.Model == Path.Combine(paths.Project, "local", "models", current) ? current : paths.Model;
            CaptionLabel(dialog, "专业词汇", 24, 197, 94, 28, 14, true);
            CaptionLabel(dialog, "可选", 93, 197, 62, 28, 13);
            var words = new TextBox { Text = paths.Prompt, MaxLength = 512 };
            words.HandleCreated += (s, e) => SendMessage(words.Handle, 0x1501, (IntPtr)1, "输入品牌名、人名等，用逗号分隔");
            Field(dialog, words, "专业词汇", 24, 229, 492);
            var hint = CaptionLabel(dialog, "转写在本机完成，请使用已安装的模型。", 24, 275, 492, 36, 13);
            var cancel = ButtonFor(dialog, "取消", 295, 321, 92, () => dialog.DialogResult = DialogResult.Cancel);
            dialog.CancelButton = cancel;
            dialog.AcceptButton = ButtonFor(dialog, "保存设置", 393, 321, 123, () => {
                try
                {
                    paths.SetTranscription(models.Text.Trim(), words.Text.Trim());
                    dialog.DialogResult = DialogResult.OK;
                }
                catch (Exception error)
                {
                    hint.Text = error.Message;
                    hint.ForeColor = Color.FromArgb(197, 50, 43);
                }
            }, Appearance.Filled, Symbol.Check);
            dialog.ActiveControl = words;
            return dialog;
        }
    }
}
