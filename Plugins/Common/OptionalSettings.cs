// Shared by several plugins (linked into each project as Common\OptionalSettings.cs).
// Reads and edits the optional settings added in pGina Plus 1.1.0.  These settings
// are only written to the registry when an administrator changes them.

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;

using Microsoft.Win32;

using pGina.Shared.Settings;

namespace pGina.Plugin.Common
{
    internal class OptionalSettings
    {
        private readonly string m_key;

        public OptionalSettings(Guid plugin)
        {
            m_key = string.Format(@"{0}\Plugins\{1}", pGinaDynamicSettings.pGinaRoot, plugin);
        }

        private object Raw(string name)
        {
            try
            {
                using (RegistryKey key = Registry.LocalMachine.OpenSubKey(m_key))
                    return key == null ? null : key.GetValue(name);
            }
            catch
            {
                return null;
            }
        }

        public bool GetBool(string name, bool def)
        {
            object v = Raw(name);
            if (v == null) return def;
            if (v is int) return (int)v != 0;
            bool b;
            return bool.TryParse(Convert.ToString(v).Trim(), out b) ? b : def;
        }

        public int GetInt(string name, int def)
        {
            object v = Raw(name);
            if (v == null) return def;
            if (v is int) return (int)v;
            int i;
            return int.TryParse(Convert.ToString(v).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out i) ? i : def;
        }

        public string GetString(string name, string def)
        {
            object v = Raw(name);
            return v == null ? def : Convert.ToString(v);
        }

        public string[] GetList(string name)
        {
            object v = Raw(name);
            string[] list = v as string[];
            if (list == null)
                list = v == null ? new string[0] : new string[] { Convert.ToString(v) };
            return list.Select(s => (s ?? "").Trim()).Where(s => s.Length > 0).ToArray();
        }

        public void Set(string name, object value)
        {
            using (RegistryKey key = Registry.LocalMachine.CreateSubKey(m_key))
                key.SetValue(name, value);
        }
    }

    /// <summary>
    /// A set of optional settings that is edited in a small dialog.  The values are
    /// written when the main dialog of the plugin saves (Save()).
    /// </summary>
    internal class OptionsEditor
    {
        private enum Kind { Bool, Int, Text, List, Choice }

        private class Option
        {
            public Kind Kind;
            public string Name, Label, Help, DependsOn, DisabledBy;
            public object Value, Original;
            public int Min, Max;
            public string[] Choices;
            public Func<string[], string> Validate;
        }

        private readonly OptionalSettings m_settings;
        private readonly string m_title;
        private readonly List<Option> m_options = new List<Option>();

        public OptionsEditor(Guid plugin, string title)
        {
            m_settings = new OptionalSettings(plugin);
            m_title = title;
        }

        private OptionsEditor Add(Option o)
        {
            o.Original = o.Value;
            m_options.Add(o);
            return this;
        }

        public OptionsEditor Bool(string name, string label, string help = null, bool def = false, string dependsOn = null)
        {
            return Add(new Option { Kind = Kind.Bool, Name = name, Label = label, Help = help, Value = m_settings.GetBool(name, def), DependsOn = dependsOn });
        }

        public OptionsEditor Int(string name, string label, int def, int min, int max, string help = null, string dependsOn = null)
        {
            return Add(new Option { Kind = Kind.Int, Name = name, Label = label, Help = help, Min = min, Max = max, DependsOn = dependsOn,
                Value = Math.Max(min, Math.Min(max, m_settings.GetInt(name, def))) });
        }

        public OptionsEditor Text(string name, string label, string def, string help = null, string dependsOn = null, Func<string[], string> validate = null)
        {
            return Add(new Option { Kind = Kind.Text, Name = name, Label = label, Help = help, Value = m_settings.GetString(name, def), DependsOn = dependsOn, Validate = validate });
        }

        public OptionsEditor Choice(string name, string label, string[] choices, string help = null, string dependsOn = null)
        {
            string v = m_settings.GetString(name, choices[0]);
            string match = choices.FirstOrDefault(c => string.Equals(c, v, StringComparison.OrdinalIgnoreCase)) ?? choices[0];
            return Add(new Option { Kind = Kind.Choice, Name = name, Label = label, Help = help, Choices = choices, Value = match, DependsOn = dependsOn });
        }

        /// <param name="validate">returns an error message or null</param>
        public OptionsEditor List(string name, string label, string help = null, Func<string[], string> validate = null, string dependsOn = null)
        {
            return Add(new Option { Kind = Kind.List, Name = name, Label = label, Help = help, Value = m_settings.GetList(name), Validate = validate, DependsOn = dependsOn });
        }

        /// <summary>
        /// Disables an option in the editor while the Bool option other is on.
        /// The stored value is kept.
        /// </summary>
        public OptionsEditor DisableWhile(string name, string other)
        {
            m_options.First(x => x.Name == name).DisabledBy = other;
            return this;
        }

        private bool IsActive(Option o, Dictionary<string, Control> controls)
        {
            for (Option d = o; d != null && d.DependsOn != null; d = m_options.First(x => x.Name == d.DependsOn))
                if (!((CheckBox)controls[d.DependsOn]).Checked)
                    return false;
            return true;
        }

        /// <summary>
        /// Adds a bar with a button that opens the editor to the bottom of the form.
        /// </summary>
        public void AttachTo(Form form, string buttonText)
        {
            const int height = 34;
            // keep the existing controls where they are while the form grows
            List<KeyValuePair<Control, AnchorStyles>> anchors = new List<KeyValuePair<Control, AnchorStyles>>();
            foreach (Control c in form.Controls)
            {
                if (c.Dock == DockStyle.None)
                {
                    anchors.Add(new KeyValuePair<Control, AnchorStyles>(c, c.Anchor));
                    c.Anchor = (c.Anchor & ~AnchorStyles.Bottom) | AnchorStyles.Top;
                }
            }
            if (form.MaximumSize.Height > 0)
                form.MaximumSize = new Size(form.MaximumSize.Width, form.MaximumSize.Height + height);
            form.ClientSize = new Size(form.ClientSize.Width, form.ClientSize.Height + height);
            foreach (KeyValuePair<Control, AnchorStyles> a in anchors)
                a.Key.Anchor = a.Value;

            Panel bar = new Panel { Dock = DockStyle.Bottom, Height = height, Padding = new Padding(8, 4, 8, 6) };
            Button b = new Button { Text = buttonText, AutoSize = true, Dock = DockStyle.Left, Padding = new Padding(6, 0, 6, 0) };
            b.Click += delegate { Edit(form); };
            bar.Controls.Add(b);
            form.Controls.Add(bar);
            bar.SendToBack();
        }

        public void Edit(IWin32Window owner)
        {
            using (Form dlg = new Form())
            {
                const int width = 520;
                dlg.Text = m_title;
                dlg.StartPosition = FormStartPosition.CenterParent;
                dlg.FormBorderStyle = FormBorderStyle.FixedDialog;
                dlg.MinimizeBox = dlg.MaximizeBox = false;
                dlg.ShowInTaskbar = false;
                dlg.AutoSize = true;
                dlg.AutoSizeMode = AutoSizeMode.GrowAndShrink;
                dlg.Padding = new Padding(10);

                FlowLayoutPanel panel = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Fill };
                panel.Controls.Add(new Label { Text = "These options are off by default. Changes are saved together with the other settings of the plugin.", AutoSize = true, MaximumSize = new Size(width, 0), Margin = new Padding(3, 3, 3, 10) });

                Dictionary<string, Control> controls = new Dictionary<string, Control>();
                foreach (Option o in m_options)
                {
                    Control c;
                int indent = 0;
                    if (o.Kind == Kind.Bool)
                    {
                    // indent a check box below the check box it depends on
                    for (Option d = o; d.DependsOn != null; d = m_options.First(x => x.Name == d.DependsOn))
                        indent += 18;
                    c = new CheckBox { Text = o.Label, Checked = (bool)o.Value, AutoSize = true, MaximumSize = new Size(width - indent, 0), Margin = new Padding(3 + indent, 8, 3, 2) };
                    }
                    else
                    {
                        panel.Controls.Add(new Label { Text = o.Label, AutoSize = true, MaximumSize = new Size(width, 0), Margin = new Padding(3, 10, 3, 2) });
                        switch (o.Kind)
                        {
                            case Kind.Int:
                                c = new NumericUpDown { Minimum = o.Min, Maximum = o.Max, Value = (int)o.Value, Width = 90 };
                                break;
                            case Kind.Choice:
                                ComboBox cb = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 260 };
                                cb.Items.AddRange(o.Choices);
                                cb.SelectedItem = (string)o.Value;
                                c = cb;
                                break;
                            case Kind.List:
                                c = new TextBox { Multiline = true, AcceptsReturn = true, ScrollBars = ScrollBars.Vertical, Width = width, Height = 80, Text = string.Join("\r\n", (string[])o.Value) };
                                break;
                            default:
                                c = new TextBox { Width = width, Text = (string)o.Value };
                                break;
                        }
                    }
                    controls[o.Name] = c;
                    panel.Controls.Add(c);
                    if (!string.IsNullOrEmpty(o.Help))
                    panel.Controls.Add(new Label { Text = o.Help, AutoSize = true, MaximumSize = new Size(width - 18 - indent, 0), ForeColor = SystemColors.GrayText, Margin = new Padding(o.Kind == Kind.Bool ? 20 + indent : 3, 0, 3, 2) });
                }

                // an option may depend on an option that depends on another one
                EventHandler update = delegate
                {
                foreach (Option o in m_options.Where(x => x.DependsOn != null || x.DisabledBy != null))
                    {
                    bool enabled = IsActive(o, controls);
                    if (enabled && o.DisabledBy != null)
                    {
                        Option other = m_options.First(x => x.Name == o.DisabledBy);
                        enabled = !(IsActive(other, controls) && ((CheckBox)controls[other.Name]).Checked);
                    }
                        controls[o.Name].Enabled = enabled;
                    }
                };
                update(null, EventArgs.Empty);
            foreach (string master in m_options.SelectMany(x => new string[] { x.DependsOn, x.DisabledBy }).Where(x => x != null).Distinct())
                    ((CheckBox)controls[master]).CheckedChanged += update;

                Button ok = new Button { Text = "OK", AutoSize = true };
                Button cancel = new Button { Text = "Cancel", AutoSize = true, DialogResult = DialogResult.Cancel };
                ok.Click += delegate
                {
                    Dictionary<Option, object> values = new Dictionary<Option, object>();
                    foreach (Option o in m_options)
                    {
                        Control c = controls[o.Name];
                        switch (o.Kind)
                        {
                            case Kind.Bool: values[o] = ((CheckBox)c).Checked; break;
                            case Kind.Int: values[o] = (int)((NumericUpDown)c).Value; break;
                            case Kind.Choice: values[o] = (string)((ComboBox)c).SelectedItem; break;
                            case Kind.List:
                                string[] list = c.Text.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).Select(s => s.Trim()).Where(s => s.Length > 0).ToArray();
                                string error = o.Validate == null ? null : o.Validate(list);
                                if (error != null)
                                {
                                    MessageBox.Show(dlg, error, m_title, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                                    return;
                                }
                                values[o] = list;
                                break;
                            default:
                                string textError = o.Validate == null || !c.Enabled ? null : o.Validate(new string[] { c.Text.Trim() });
                                if (textError != null)
                                {
                                    MessageBox.Show(dlg, textError, m_title, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                                    return;
                                }
                                values[o] = c.Text.Trim();
                                break;
                        }
                    }
                    foreach (KeyValuePair<Option, object> kv in values)
                        kv.Key.Value = kv.Value;
                    dlg.DialogResult = DialogResult.OK;
                };

                FlowLayoutPanel buttons = new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, AutoSize = true, Anchor = AnchorStyles.Right, Margin = new Padding(0, 12, 0, 0) };
                buttons.Controls.Add(cancel);
                buttons.Controls.Add(ok);
            // laid out from right to left, but the Tab key goes from left to right
            ok.TabIndex = 0;
            cancel.TabIndex = 1;
                panel.Controls.Add(buttons);
                dlg.Controls.Add(panel);
                dlg.CancelButton = cancel;
                dlg.ShowDialog(owner);
            }
        }

        /// <summary>
        /// Current (possibly unsaved) value of a Bool option.
        /// </summary>
        public bool GetBool(string name)
        {
            Option o = m_options.FirstOrDefault(x => x.Name == name);
            return o != null && o.Kind == Kind.Bool && (bool)o.Value;
        }

        /// <summary>
        /// Writes the settings that were changed.
        /// </summary>
        public void Save()
        {
            foreach (Option o in m_options)
            {
                bool changed = o.Kind == Kind.List ? !((string[])o.Value).SequenceEqual((string[])o.Original) : !o.Value.Equals(o.Original);
                if (changed)
                {
                    m_settings.Set(o.Name, o.Value);
                    o.Original = o.Value;
                }
            }
        }
    }
}
