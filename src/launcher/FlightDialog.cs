using System;
using System.Drawing;
using System.Windows.Forms;

// Same layout and wording as the WC3 launcher.
internal sealed class FlightDialog : Form
{
    readonly Color accent = Color.FromArgb(111, 235, 215);
    readonly Color muted = Color.FromArgb(178, 199, 212);
    readonly Panel preview = new Panel();
    readonly TrackBar opacity, mouseZone, stickZone, range, sensitivity;
    readonly CheckBox invert, wheel;

    Label Caption(string text, int x, int y, int w, int h, float size, Color color)
    {
        var label = new Label { Text = text, Font = new Font(Font.FontFamily, size, GraphicsUnit.Pixel),
            ForeColor = color, TextAlign = ContentAlignment.MiddleLeft, UseMnemonic = false };
        label.SetBounds(x, y, w, h);
        Controls.Add(label);
        return label;
    }

    TrackBar Slider(string title, int y, int min, int max, int value, string unit)
    {
        var label = Caption(title, 30, y, 155, 34, 16, Color.White);
        var number = Caption(value + unit, 480, y, 58, 34, 17, accent);
        number.TextAlign = ContentAlignment.MiddleRight;
        var slider = new TrackBar { Minimum = min, Maximum = max, Value = value,
            AccessibleName = title, LargeChange = max == 10 ? 1 : 5, AutoSize = false,
            TickStyle = TickStyle.None, BackColor = BackColor };
        slider.SetBounds(185, y + 5, 294, 28);
        slider.ValueChanged += delegate { number.Text = slider.Value + unit; };
        slider.EnabledChanged += delegate {
            var dim = Color.FromArgb(114,137,153);
            label.ForeColor = slider.Enabled ? Color.White : dim;
            number.ForeColor = slider.Enabled ? accent : dim;
        };
        Controls.Add(slider);
        return slider;
    }

    CheckBox Toggle(string title, int x, bool value)
    {
        var toggle = new CheckBox { Text = title, Checked = value };
        toggle.SetBounds(x, 478, 235, 34);
        Controls.Add(toggle);
        return toggle;
    }

    Button Command(string title, int x, bool primary)
    {
        var button = new Button { Text = title, FlatStyle = FlatStyle.Flat, Cursor = Cursors.Hand,
            ForeColor = primary ? BackColor : Color.White,
            BackColor = primary ? accent : Color.FromArgb(25,46,62) };
        button.FlatAppearance.BorderSize = 0;
        button.SetBounds(x, 529, 156, 44);
        Controls.Add(button);
        return button;
    }

    internal FlightDialog(Settings state)
    {
        Icon = Launcher.AppIcon;
        Text = "銀河飛將 IV  ｜  飛行設定";
        ClientSize = new Size(566, 600);
        Font = new Font("Microsoft JhengHei UI", 16, GraphicsUnit.Pixel);
        BackColor = Color.FromArgb(12,24,36);
        ForeColor = Color.White;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = false;
        StartPosition = FormStartPosition.CenterParent;
        Caption("操控裝置",30,15,155,35,20,accent);
        var device = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = "操控裝置" };
        device.Items.AddRange(Settings.Devices);
        device.SetBounds(185,19,351,32);
        Controls.Add(device);
        device.Enabled = state.Device >= 0;
        if (!device.Enabled) device.Items.Add("沿用遊戲設定");
        device.SelectedIndex = device.Enabled ? state.Device : Settings.Devices.Length;
        Caption(device.Enabled ? "與飛行中的 Alt＋O 同步。手把按鍵與控制軸可在「校正搖桿」調整。"
            : "無法辨識操控設定。請在飛行中按 Alt＋O 選擇操控方式並儲存。",30,51,510,30,14,muted);
        opacity = Slider("通話底色不透明度",155,0,100,state.Opacity,"%");
        preview.SetBounds(30,87,506,60);
        preview.Paint += PaintRadio;
        Controls.Add(preview);
        opacity.ValueChanged += delegate { preview.Invalidate(); };
        Caption("滑鼠控制模式",30,206,155,35,20,accent);
        var mode = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = "滑鼠控制模式" };
        mode.Items.AddRange(new[] {"傳統（依游標位置轉向）", "相對移動（FPS）"});
        mode.SetBounds(185,210,351,32);
        Controls.Add(mode);
        var hint = Caption("",30,246,510,49,14,muted);
        sensitivity = Slider("相對移動靈敏度",300,25,200,state.Sensitivity,"%");
        mouseZone = Slider("滑鼠死區",343,0,10,state.Mouse,"");
        range = Slider("滑鼠轉向行程",386,10,100,state.Range,"%");
        stickZone = Slider("搖桿死區",429,0,10,state.Stick,"");
        mode.SelectedIndexChanged += delegate {
            bool relative = mode.SelectedIndex == 1;
            sensitivity.Enabled = relative;
            mouseZone.Enabled = range.Enabled = !relative;
            hint.Text = relative
                ? "移動滑鼠才轉向，停手即停止輸入。快速移動仍受戰機轉速限制。\r\n只使用靈敏度，保留傳統模式的死區與行程設定。"
                : "滑鼠離中心越遠，轉向越快。回到中心才停止轉向。\r\n行程越短越靈敏。死區設為 0 仍可能需要移動幾個像素。";
        };
        mode.SelectedIndex = state.Relative ? 1 : 0;
        invert = Toggle("反轉滑鼠 Y 軸",31,state.Invert);
        wheel = Toggle("滑鼠滾輪控制油門",290,state.Wheel);
        Command("還原預設值",30,false).Click += delegate {
            opacity.Value = 55;
            mouseZone.Value = stickZone.Value = 2;
            range.Value = 100;
            mode.SelectedIndex = 0;
            sensitivity.Value = 100;
            invert.Checked = false;
            wheel.Checked = true;
        };
        var cancel = Command("取消",205,false);
        cancel.DialogResult = DialogResult.Cancel;
        CancelButton = cancel;
        var apply = Command("套用設定",380,true);
        AcceptButton = apply;
        apply.Click += delegate {
            state.Opacity = opacity.Value;
            state.Mouse = mouseZone.Value;
            state.Stick = stickZone.Value;
            state.Range = range.Value;
            state.Relative = mode.SelectedIndex == 1;
            state.Sensitivity = sensitivity.Value;
            state.Invert = invert.Checked;
            state.Wheel = wheel.Checked;
            if (device.Enabled) state.Device = device.SelectedIndex;
            try { state.SaveFlight(); DialogResult = DialogResult.OK; }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, "無法儲存設定"); }
        };
    }

    void PaintRadio(object sender, PaintEventArgs e)
    {
        var g = e.Graphics;
        var bounds = preview.ClientRectangle;
        using (var sky = new System.Drawing.Drawing2D.LinearGradientBrush(bounds,
            Color.FromArgb(17,36,69), Color.FromArgb(98,142,160), 15f))
            g.FillRectangle(sky, bounds);
        var stars = new Random(3);
        for (int i=0; i<95; ++i) {
            int size = i%7 == 0 ? 2 : 1;
            g.FillRectangle(Brushes.White, stars.Next(bounds.Width), stars.Next(bounds.Height), size, size);
        }
        int cy = bounds.Height / 2, cx = bounds.Width / 2;
        using (var plate = new SolidBrush(Color.FromArgb((opacity.Value*255+50)/100,7,19,33)))
            g.FillRectangle(plate, cx-188, cy-22, 376, 44);
        const string message = "狂人：收到，上校。";
        using (var face = new Font(Font.FontFamily, 21, GraphicsUnit.Pixel))
        using (var format = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
        {
            for (int dx = -1; dx <= 1; ++dx)
                for (int dy = -1; dy <= 1; ++dy)
                    g.DrawString(message,face,Brushes.Black,cx+dx,cy+dy,format);
            g.DrawString(message,face,Brushes.White,cx,cy,format);
        }
    }
}
