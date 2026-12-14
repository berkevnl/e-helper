using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using EHelper.Core;
using EHelper.Services;
using Button = System.Windows.Controls.Button;
using UserControl = System.Windows.Controls.UserControl;

namespace EHelper.UI
{
    /// <summary>
    /// Özel fan modlarının listesi: seçme, yeni mod oluşturma (adı ve eğrisiyle) ve seçili modun eğrisini düzenleme.
    /// Liste, çağıran pencerenin verdiği ayar listesine doğrudan yazılır; kaydetme çağıranın sorumluluğundadır.
    /// </summary>
    public partial class CustomModePanel : UserControl
    {
        private List<CustomFanMode> _modes = new();
        private bool _isDark;
        private string _accentHex = "#22D3EE";

        /// <summary>Seçili özel mod; yoksa null.</summary>
        public CustomFanMode? Selected { get; private set; }

        /// <summary>Seçim veya seçili modun eğrisi değiştiğinde tetiklenir.</summary>
        public event Action? Changed;

        public CustomModePanel()
        {
            InitializeComponent();
        }

        public void Initialize(List<CustomFanMode> modes, bool isDark, string accentHex, string? selectedId)
        {
            _modes = modes;
            _isDark = isDark;
            _accentHex = accentHex;

            TxtNone.Text = LocalizationManager.CustomModesNone;
            BtnNew.Content = LocalizationManager.CustomModeNewBtn;
            BtnEdit.Content = LocalizationManager.CustomModeEditBtn;
            BtnDelete.Content = LocalizationManager.CustomModeDeleteBtn;
            TxtNewName.ToolTip = LocalizationManager.CustomModeNameHint;

            Selected = _modes.FirstOrDefault(m => m.Id == selectedId);
            Render();
        }

        private void Render()
        {
            PnlModes.Children.Clear();
            foreach (var mode in _modes)
            {
                var chip = new Button
                {
                    Content = $"{mode.Name}  ·  {LocalizationManager.GetPowerModeName(mode.Curve.BasePowerMode)}",
                    Style = (Style)FindResource("ChipStyle"),
                    Margin = new Thickness(0, 0, 6, 6),
                };
                ChipHelper.SetSelected(chip, Selected?.Id == mode.Id);
                var id = mode.Id;
                chip.Click += (_, _) => Select(id, notify: true);
                PnlModes.Children.Add(chip);
            }

            TxtNone.Visibility = _modes.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            BtnEdit.IsEnabled = Selected != null;
            BtnDelete.IsEnabled = Selected != null;
        }

        private void BtnDelete_Click(object sender, RoutedEventArgs e)
        {
            if (Selected is null) return;
            var answer = System.Windows.MessageBox.Show(LocalizationManager.CustomModeDeleteConfirm(Selected.Name),
                "E-Helper", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (answer != MessageBoxResult.Yes) return;

            _modes.Remove(Selected);
            Selected = null;
            Render();
            Changed?.Invoke();
        }

        private void Select(string id, bool notify)
        {
            Selected = _modes.FirstOrDefault(m => m.Id == id);
            Render();
            if (notify) Changed?.Invoke();
        }

        private void BtnNew_Click(object sender, RoutedEventArgs e)
        {
            string name = TxtNewName.Text.Trim();
            if (name.Length == 0) name = LocalizationManager.CustomModeDefaultName(_modes.Count + 1);

            var result = OpenEditor(FanCurveData.Default());
            if (result is null) return;

            var mode = new CustomFanMode { Name = name, Curve = result };
            _modes.Add(mode);
            TxtNewName.Text = string.Empty;
            Select(mode.Id, notify: true);
        }

        private void BtnEdit_Click(object sender, RoutedEventArgs e)
        {
            if (Selected is null) return;
            var result = OpenEditor(Selected.Curve);
            if (result is null) return;

            Selected.Curve = result;
            Render();
            Changed?.Invoke();
        }

        /// <summary>Eğri editörünü ana pencerenin solunda açar. İptalde null döner.</summary>
        private FanCurveData? OpenEditor(FanCurveData start)
        {
            var owner = Window.GetWindow(this);
            var editor = new FanCurveEditorWindow(start.Clone(), true, _isDark, _accentHex, showToggle: false)
            {
                Owner = owner,
            };
            if (owner != null)
            {
                editor.Left = Math.Max(0, owner.Left - 572);
                editor.Top = owner.Top;
            }
            return editor.ShowDialog() == true ? editor.Result : null;
        }
    }
}
