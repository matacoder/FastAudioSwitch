using System;
using System.Text;
using System.Windows.Forms;

namespace FastAudioSwitch
{
    // A read-only box that records the next key combination pressed into it.
    internal sealed class HotkeyBox : TextBox
    {
        public const uint ModAlt = 0x0001;
        public const uint ModControl = 0x0002;
        public const uint ModShift = 0x0004;
        public const uint ModWin = 0x0008;
        public const uint ModNoRepeat = 0x4000;

        private uint _modifiers;
        private uint _key;

        public HotkeyBox()
        {
            ReadOnly = true;
            TextAlign = HorizontalAlignment.Center;
            Cursor = Cursors.Hand;
            ShortcutsEnabled = false;
        }

        public uint Modifiers
        {
            get { return _modifiers; }
        }

        public uint Key
        {
            get { return _key; }
        }

        public void SetHotkey(uint modifiers, uint key)
        {
            _modifiers = modifiers;
            _key = key;
            UpdateText();
        }

        public void UpdateText()
        {
            Text = Describe(_modifiers, _key);
        }

        public static string Describe(uint modifiers, uint key)
        {
            if (key == 0)
                return Loc.T("s.hotkeyNone");

            var text = new StringBuilder();
            if ((modifiers & ModControl) != 0) text.Append("Ctrl + ");
            if ((modifiers & ModAlt) != 0) text.Append("Alt + ");
            if ((modifiers & ModShift) != 0) text.Append("Shift + ");
            if ((modifiers & ModWin) != 0) text.Append("Win + ");
            text.Append(KeyName((Keys)key));
            return text.ToString();
        }

        private static string KeyName(Keys key)
        {
            if (key >= Keys.D0 && key <= Keys.D9)
                return ((char)('0' + (key - Keys.D0))).ToString();
            if (key >= Keys.NumPad0 && key <= Keys.NumPad9)
                return "Num " + (key - Keys.NumPad0);
            return key.ToString();
        }

        // ProcessCmdKey sees Alt and Tab combinations that KeyDown never gets.
        protected override bool ProcessCmdKey(ref Message message, Keys keyData)
        {
            if (!Focused)
                return base.ProcessCmdKey(ref message, keyData);

            Keys key = keyData & Keys.KeyCode;

            if (key == Keys.Escape || key == Keys.Delete || key == Keys.Back)
            {
                _modifiers = 0;
                _key = 0;
                UpdateText();
                OnHotkeyChanged();
                return true;
            }

            if (key == Keys.ControlKey || key == Keys.Menu || key == Keys.ShiftKey ||
                key == Keys.LWin || key == Keys.RWin || key == Keys.None)
                return true;

            uint modifiers = 0;
            if ((keyData & Keys.Control) == Keys.Control) modifiers |= ModControl;
            if ((keyData & Keys.Alt) == Keys.Alt) modifiers |= ModAlt;
            if ((keyData & Keys.Shift) == Keys.Shift) modifiers |= ModShift;

            // A bare letter would swallow normal typing everywhere in Windows.
            if (modifiers == 0)
                return true;

            _modifiers = modifiers;
            _key = (uint)key;
            UpdateText();
            OnHotkeyChanged();
            return true;
        }

        public event EventHandler HotkeyChanged;

        private void OnHotkeyChanged()
        {
            EventHandler handler = HotkeyChanged;
            if (handler != null)
                handler(this, EventArgs.Empty);
        }
    }
}
