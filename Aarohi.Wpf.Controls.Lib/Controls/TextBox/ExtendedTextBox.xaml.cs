using Aarohi.Classes;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Navigation;
using System.Windows.Shapes;

namespace AarohiWpfControls.Controls.TextBox
{
    /// <summary>
    /// Interaction logic for ExtendedTextBox.xaml
    /// </summary>
    public partial class ExtendedTextBox : UserControl
    {
        // -------------------------------------------------
        // Dependency Properties (Allow Binding in WPF)
        // -------------------------------------------------

        public static readonly DependencyProperty LeftTextProperty =
            DependencyProperty.Register(nameof(LeftText), typeof(string), typeof(ExtendedTextBox),
                new FrameworkPropertyMetadata(string.Empty, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, OnLeftTextChanged));

        public string LeftText
        {
            get => (string)GetValue(LeftTextProperty);
            set => SetValue(LeftTextProperty, value);
        }

        public static readonly DependencyProperty ItemsProperty =
            DependencyProperty.Register(nameof(Items), typeof(ObservableCollection<string>), typeof(ExtendedTextBox),
                new PropertyMetadata(null, OnItemsChanged));

        public ObservableCollection<string> Items
        {
            get => (ObservableCollection<string>)GetValue(ItemsProperty);
            set => SetValue(ItemsProperty, value);
        }

        public static readonly DependencyProperty LeftWidthProperty =
            DependencyProperty.Register(nameof(LeftWidth), typeof(int), typeof(ExtendedTextBox),
                new FrameworkPropertyMetadata(100, FrameworkPropertyMetadataOptions.AffectsMeasure, OnLayoutChanged));

        public int LeftWidth
        {
            get => (int)GetValue(LeftWidthProperty);
            set => SetValue(LeftWidthProperty, value);
        }

        public static readonly DependencyProperty RightWidthProperty =
            DependencyProperty.Register(nameof(RightWidth), typeof(int), typeof(ExtendedTextBox),
                new FrameworkPropertyMetadata(90, FrameworkPropertyMetadataOptions.AffectsMeasure, OnLayoutChanged));

        public int RightWidth
        {
            get => (int)GetValue(RightWidthProperty);
            set => SetValue(RightWidthProperty, value);
        }

        public static readonly DependencyProperty UseRightWidthProperty =
            DependencyProperty.Register(nameof(UseRightWidth), typeof(bool), typeof(ExtendedTextBox),
                new PropertyMetadata(true, OnLayoutChanged));

        public bool UseRightWidth
        {
            get => (bool)GetValue(UseRightWidthProperty);
            set => SetValue(UseRightWidthProperty, value);
        }

        public static readonly DependencyProperty LeftEditableProperty =
            DependencyProperty.Register(nameof(LeftEditable), typeof(bool), typeof(ExtendedTextBox),
                new PropertyMetadata(true, (d, e) => ((ExtendedTextBox)d).txtLeft.IsReadOnly = !(bool)e.NewValue));

        public bool LeftEditable
        {
            get => (bool)GetValue(LeftEditableProperty);
            set => SetValue(LeftEditableProperty, value);
        }

        public static readonly DependencyProperty LeftNumericOnlyProperty =
            DependencyProperty.Register(nameof(LeftNumericOnly), typeof(bool), typeof(ExtendedTextBox), new PropertyMetadata(false));

        public bool LeftNumericOnly
        {
            get => (bool)GetValue(LeftNumericOnlyProperty);
            set => SetValue(LeftNumericOnlyProperty, value);
        }

        public static readonly DependencyProperty LeftAllowDecimalProperty =
            DependencyProperty.Register(nameof(LeftAllowDecimal), typeof(bool), typeof(ExtendedTextBox), new PropertyMetadata(true));

        public bool LeftAllowDecimal
        {
            get => (bool)GetValue(LeftAllowDecimalProperty);
            set => SetValue(LeftAllowDecimalProperty, value);
        }

        public bool AutoConvertOnUnitChange { get; set; } = true;
        public bool ShowConversionErrorMessageBox { get; set; } = true;
        public string ConversionErrorTitle { get; set; } = "Unit Conversion Error";
        public string? QuantityName { get; set; }
        public string? DefaultUnit { get; set; }
        public string? ParameterName { get; set; }
        public string NumberFormat { get; set; } = "0.###";
        public bool UseHighPrecisionConversion { get; set; } = true;
        public bool LeftAllowScientific { get; set; } = false;
        public string? CurrentUnit => SelectedItem;
        public int LeftMaxLength
        {
            get => txtLeft.MaxLength;
            set => txtLeft.MaxLength = value;
        }

        // Canonical value in DefaultUnit to avoid rounding drift across unit switches
        private double? _canonicalDefaultValue;
        private bool _updatingFromCode;

        // State
        private bool _suppressTextChanged;
        private bool _suppressComboChanged;
        private bool _autoConverting;
        private bool _bulkItemsUpdate;
        private int _lastGoodSelectedIndex = -1;
        private string? _previousUnit;

        // Events
        public event EventHandler? LeftTextChanged;
        public event EventHandler? SelectedIndexChanged;
        public event EventHandler? ValuePairChanged;

        public ExtendedTextBox()
        {
            InitializeComponent();
            Items = new ObservableCollection<string>();

            ControlChrome.SetResourceReference(Border.BackgroundProperty, "PanelBgBrush");
            ControlChrome.SetResourceReference(Border.BorderBrushProperty, "AppBrush.Border");
            UnitSeparator.SetResourceReference(Border.BackgroundProperty, "AppBrush.Border");
            txtLeft.SetResourceReference(System.Windows.Controls.TextBox.ForegroundProperty, "TextBrush");
            txtLeft.SetResourceReference(System.Windows.Controls.TextBox.CaretBrushProperty, "AppBrush.Primary");
            cmbRight.SetResourceReference(ComboBox.BackgroundProperty, "PanelBgBrush");
            cmbRight.SetResourceReference(ComboBox.ForegroundProperty, "TextBrush");
            DataObject.AddPastingHandler(txtLeft, TxtLeft_Pasting);
            txtLeft.GotKeyboardFocus += (_, _) =>
            {
                if (!txtLeft.IsReadOnly)
                    txtLeft.SelectAll();
            };

            MouseEnter += (_, _) => UpdateChromeState();
            MouseLeave += (_, _) => UpdateChromeState();
            IsKeyboardFocusWithinChanged += (_, _) => UpdateChromeState();
        }

        // -------------------------------------------------
        // DP Callbacks
        // -------------------------------------------------

        private static void OnLeftTextChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            var ctrl = (ExtendedTextBox)d;
            if (!ctrl._updatingFromCode && !ctrl._autoConverting)
                ctrl._canonicalDefaultValue = null;
            ctrl._suppressTextChanged = true;
            ctrl.txtLeft.Text = (string)e.NewValue ?? string.Empty;
            ctrl._suppressTextChanged = false;
            ctrl.LeftTextChanged?.Invoke(ctrl, EventArgs.Empty);
            ctrl.ValuePairChanged?.Invoke(ctrl, EventArgs.Empty);
        }

        private static void OnItemsChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            ((ExtendedTextBox)d).SyncComboFromItems();
        }

        private static void OnLayoutChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            ((ExtendedTextBox)d).UpdateLayoutParts();
        }

        // -------------------------------------------------
        // Layout Logic
        // -------------------------------------------------

        private void UpdateLayoutParts()
        {
            double unitWidth = Math.Max(76, RightWidth);
            double valueWidth = Math.Max(80, LeftWidth);

            if (Items == null || Items.Count == 0)
            {
                ColLeft.Width = new GridLength(1, GridUnitType.Star);
                ColSeparator.Width = new GridLength(0);
                ColRight.Width = new GridLength(0);
                UnitSeparator.Visibility = Visibility.Collapsed;
                cmbRight.Visibility = Visibility.Collapsed;
                return;
            }

            ColSeparator.Width = new GridLength(1);
            UnitSeparator.Visibility = Visibility.Visible;
            cmbRight.Visibility = Visibility.Visible;
            if (UseRightWidth)
            {
                ColRight.Width = new GridLength(unitWidth);
                ColLeft.Width = new GridLength(1, GridUnitType.Star);
            }
            else
            {
                ColLeft.Width = new GridLength(valueWidth);
                ColRight.Width = new GridLength(1, GridUnitType.Star);
            }
        }

        private void UpdateChromeState()
        {
            if (IsKeyboardFocusWithin)
            {
                ControlChrome.BorderThickness = new Thickness(1.5);
                ControlChrome.SetResourceReference(Border.BorderBrushProperty, "AppBrush.Primary");
                return;
            }

            ControlChrome.BorderThickness = new Thickness(1);
            ControlChrome.SetResourceReference(
                Border.BorderBrushProperty,
                IsMouseOver ? "AppBrush.BorderStrong" : "AppBrush.Border");
        }

        // -------------------------------------------------
        // Logic Ported from WinForms
        // -------------------------------------------------

        private void SyncComboFromItems()
        {
            string? oldSelected = SelectedItem;
            _suppressComboChanged = true;

            cmbRight.ItemsSource = null;
            cmbRight.ItemsSource = Items;

            if (Items == null || Items.Count == 0)
            {
                cmbRight.SelectedIndex = -1;
                _lastGoodSelectedIndex = -1;
                _previousUnit = null;
            }
            else
            {
                int idx = -1;
                if (!string.IsNullOrWhiteSpace(DefaultUnit))
                    idx = FindUnitIndex(DefaultUnit);

                if (idx < 0 && !string.IsNullOrWhiteSpace(oldSelected))
                    idx = FindUnitIndex(oldSelected);

                if (idx < 0) idx = 0;

                cmbRight.SelectedIndex = idx;
                _lastGoodSelectedIndex = idx;
                _previousUnit = SelectedItem;
            }

            _suppressComboChanged = false;
            UpdateLayoutParts();
            ValuePairChanged?.Invoke(this, EventArgs.Empty);
        }

        private int FindUnitIndex(string? unit)
        {
            if (string.IsNullOrWhiteSpace(unit)) return -1;
            for (int i = 0; i < (Items?.Count ?? 0); i++)
            {
                if (string.Equals(Items[i].Trim(), unit.Trim(), StringComparison.OrdinalIgnoreCase))
                    return i;
            }
            return -1;
        }

        public string? SelectedItem => cmbRight.SelectedItem as string;
        public int SelectedIndex
        {
            get => cmbRight.SelectedIndex;
            set => cmbRight.SelectedIndex = value;
        }

        public void SetUnits(IEnumerable<string>? units)
        {
            _bulkItemsUpdate = true;
            Items.Clear();
            if (units != null)
            {
                foreach (var u in units.Where(x => !string.IsNullOrWhiteSpace(x)))
                    Items.Add(u.Trim());
            }
            _bulkItemsUpdate = false;
            SyncComboFromItems();
        }

        // -------------------------------------------------
        // Input Handling
        // -------------------------------------------------

        private void TxtLeft_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
        {
            if (_suppressTextChanged) return;
            if (!_updatingFromCode && !_autoConverting)
                _canonicalDefaultValue = null;
            LeftText = txtLeft.Text; // Sync DP
            LeftTextChanged?.Invoke(this, EventArgs.Empty);
            ValuePairChanged?.Invoke(this, EventArgs.Empty);
        }

        private void TxtLeft_PreviewTextInput(object sender, TextCompositionEventArgs e)
        {
            if (!LeftNumericOnly || string.IsNullOrEmpty(e.Text)) return;

            char ch = e.Text[0];
            char dec = CultureInfo.CurrentCulture.NumberFormat.NumberDecimalSeparator[0];
            int caret = txtLeft.SelectionStart;
            string current = txtLeft.Text ?? string.Empty;
            string afterReplace = txtLeft.SelectionLength > 0
                ? current.Remove(caret, txtLeft.SelectionLength)
                : current;

            if (char.IsDigit(ch))
                return;

            if (ch == '-' && caret == 0 && !afterReplace.Contains('-'))
                return;

            if (LeftAllowDecimal && (ch == '.' || ch == dec))
            {
                int expIdx = afterReplace.IndexOfAny(new[] { 'e', 'E' });
                bool beforeExp = expIdx < 0 || caret <= expIdx;
                if (beforeExp && !afterReplace.Contains('.') && !afterReplace.Contains(dec))
                    return;
            }

            if (LeftAllowScientific)
            {
                if ((ch == 'e' || ch == 'E') && caret > 0 && !afterReplace.Contains('e') && !afterReplace.Contains('E'))
                    return;

                if ((ch == '+' || ch == '-') && caret > 0 && (afterReplace[caret - 1] == 'e' || afterReplace[caret - 1] == 'E'))
                    return;
            }

            e.Handled = true;
        }

        private void TxtLeft_Pasting(object sender, DataObjectPastingEventArgs e)
        {
            if (!LeftNumericOnly) return;

            if (!e.DataObject.GetDataPresent(DataFormats.Text))
            {
                e.CancelCommand();
                return;
            }

            string pasted = (e.DataObject.GetData(DataFormats.Text) as string ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(pasted))
            {
                e.CancelCommand();
                return;
            }

            string current = txtLeft.Text ?? string.Empty;
            int caret = txtLeft.SelectionStart;
            string candidate = current.Remove(caret, txtLeft.SelectionLength).Insert(caret, pasted);

            bool valid;
            if (!LeftAllowDecimal)
            {
                valid = long.TryParse(candidate, NumberStyles.Integer, CultureInfo.InvariantCulture, out _);
            }
            else if (LeftAllowScientific)
            {
                valid = (double.TryParse(candidate, NumberStyles.Float, CultureInfo.InvariantCulture, out double dv) && !double.IsNaN(dv) && !double.IsInfinity(dv)) ||
                        (double.TryParse(candidate, NumberStyles.Float, CultureInfo.CurrentCulture, out double dvc) && !double.IsNaN(dvc) && !double.IsInfinity(dvc));
            }
            else
            {
                valid = decimal.TryParse(candidate, NumberStyles.Number, CultureInfo.InvariantCulture, out _) ||
                        decimal.TryParse(candidate, NumberStyles.Number, CultureInfo.CurrentCulture, out _);
            }

            if (!valid)
                e.CancelCommand();
        }

        private void CmbRight_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_suppressComboChanged) return;

            string? oldUnit = _previousUnit;
            string? newUnit = SelectedItem;

            SelectedIndexChanged?.Invoke(this, EventArgs.Empty);

            if (AutoConvertOnUnitChange)
            {
                if (!TryConvertLeftTextOnUnitChange_WithResult(oldUnit, newUnit, out string? error))
                {
                    _suppressComboChanged = true;
                    cmbRight.SelectedIndex = _lastGoodSelectedIndex;
                    _suppressComboChanged = false;

                    if (ShowConversionErrorMessageBox && !string.IsNullOrWhiteSpace(error))
                    {
                        MessageBox.Show(error, ConversionErrorTitle, MessageBoxButton.OK, MessageBoxImage.Warning);
                    }
                    return;
                }
            }

            _lastGoodSelectedIndex = cmbRight.SelectedIndex;
            _previousUnit = SelectedItem;
            ValuePairChanged?.Invoke(this, EventArgs.Empty);
        }

        private bool TryConvertLeftTextOnUnitChange_WithResult(string? oldUnit, string? newUnit, out string? error)
        {
            error = null;
            if (_autoConverting || string.IsNullOrWhiteSpace(QuantityName) ||
                string.IsNullOrWhiteSpace(oldUnit) || string.IsNullOrWhiteSpace(newUnit))
                return true;

            if (oldUnit.Equals(newUnit, StringComparison.OrdinalIgnoreCase)) return true;

            if (!TryGetCurrentValue(out double oldValue)) return true;

            try
            {
                _autoConverting = true;
                double sourceValue = oldValue;
                string sourceUnit = oldUnit!;

                if (UseHighPrecisionConversion &&
                    _canonicalDefaultValue.HasValue &&
                    !string.IsNullOrWhiteSpace(DefaultUnit))
                {
                    sourceValue = _canonicalDefaultValue.Value;
                    sourceUnit = DefaultUnit!;
                }
                else if (UseHighPrecisionConversion &&
                    !string.IsNullOrWhiteSpace(DefaultUnit) &&
                    !string.IsNullOrWhiteSpace(ParameterName))
                {
                    _canonicalDefaultValue = string.Equals(oldUnit, DefaultUnit, StringComparison.OrdinalIgnoreCase)
                        ? oldValue
                        : UnitConverisonEngine.ConvertValue(ParameterName, oldValue, oldUnit!, DefaultUnit!);
                }

                double converted = string.Equals(sourceUnit, newUnit, StringComparison.OrdinalIgnoreCase)
                    ? sourceValue
                    : (!string.IsNullOrWhiteSpace(ParameterName)
                        ? UnitConverisonEngine.ConvertValue(ParameterName, sourceValue, sourceUnit, newUnit!)
                        : UnitConverisonEngine.convert(QuantityName!, sourceValue, sourceUnit, newUnit!).value);

                string fmt = string.IsNullOrWhiteSpace(NumberFormat) ? "0.##########" : NumberFormat;
                _updatingFromCode = true;
                try
                {
                    LeftText = converted.ToString(fmt, CultureInfo.InvariantCulture);
                }
                finally
                {
                    _updatingFromCode = false;
                }
                return true;
            }
            catch (Exception ex)
            {
                error = $"Conversion failed.\n\nQuantity: {QuantityName}\nFrom: {oldUnit}\nTo: {newUnit}\nReason: {ex.Message}";
                return false;
            }
            finally
            {
                _autoConverting = false;
            }
        }

        public bool TryGetCurrentValue(out double value) => TryParseDoubleAnyCulture(LeftText, out value);

        public void SetConversionContext(string? quantityName, string? parameterName, string? defaultUnit)
        {
            QuantityName = quantityName;
            ParameterName = parameterName;
            DefaultUnit = defaultUnit;
        }

        public bool SetCurrentUnit(string? unit, bool convertCurrentValue = true)
        {
            int idx = FindUnitIndex(unit);
            if (idx < 0)
                return false;

            if (cmbRight.SelectedIndex == idx)
            {
                _lastGoodSelectedIndex = idx;
                _previousUnit = SelectedItem;
                return true;
            }

            if (convertCurrentValue)
            {
                cmbRight.SelectedIndex = idx;
                return true;
            }

            _suppressComboChanged = true;
            try
            {
                cmbRight.SelectedIndex = idx;
                _lastGoodSelectedIndex = idx;
                _previousUnit = SelectedItem;
            }
            finally
            {
                _suppressComboChanged = false;
            }

            return true;
        }

        public void SetLeftTextRaw(string? value, bool numericMode, bool treatNumericAsDefaultUnit = true)
        {
            string text = value?.Trim() ?? string.Empty;
            if (string.IsNullOrWhiteSpace(text) || !numericMode || !treatNumericAsDefaultUnit)
            {
                _canonicalDefaultValue = null;
                _updatingFromCode = true;
                try
                {
                    LeftText = value ?? string.Empty;
                }
                finally
                {
                    _updatingFromCode = false;
                }
                return;
            }

            if (!TryParseDoubleAnyCulture(text, out double defaultVal))
            {
                _canonicalDefaultValue = null;
                _updatingFromCode = true;
                try
                {
                    LeftText = text;
                }
                finally
                {
                    _updatingFromCode = false;
                }
                return;
            }

            _canonicalDefaultValue = defaultVal;

            string fromUnit = DefaultUnit?.Trim() ?? string.Empty;
            string toUnit = CurrentUnit?.Trim() ?? string.Empty;
            double displayVal = defaultVal;

            if (!string.IsNullOrWhiteSpace(fromUnit) &&
                !string.IsNullOrWhiteSpace(toUnit) &&
                !string.Equals(fromUnit, toUnit, StringComparison.OrdinalIgnoreCase) &&
                !string.IsNullOrWhiteSpace(ParameterName))
            {
                displayVal = UnitConverisonEngine.ConvertValue(ParameterName, defaultVal, fromUnit, toUnit);
            }

            string fmt = string.IsNullOrWhiteSpace(NumberFormat) ? "0.##########" : NumberFormat;
            _updatingFromCode = true;
            try
            {
                LeftText = displayVal.ToString(fmt, CultureInfo.InvariantCulture);
            }
            finally
            {
                _updatingFromCode = false;
            }
        }

        public bool TryGetBothValues(
            out double currentValue,
            out string currentUnit,
            out double defaultValue,
            out string defaultUnit,
            out string? error)
        {
            currentValue = 0;
            defaultValue = 0;
            currentUnit = CurrentUnit?.Trim() ?? string.Empty;
            defaultUnit = DefaultUnit?.Trim() ?? string.Empty;
            error = null;

            if (!TryGetCurrentValue(out currentValue))
            {
                error = "Invalid numeric value.";
                return false;
            }

            if (UseHighPrecisionConversion && _canonicalDefaultValue.HasValue)
            {
                defaultValue = _canonicalDefaultValue.Value;
                return true;
            }

            if (string.IsNullOrWhiteSpace(defaultUnit) ||
                string.IsNullOrWhiteSpace(currentUnit) ||
                string.Equals(currentUnit, defaultUnit, StringComparison.OrdinalIgnoreCase))
            {
                defaultValue = currentValue;
                return true;
            }

            try
            {
                defaultValue = !string.IsNullOrWhiteSpace(ParameterName)
                    ? UnitConverisonEngine.ConvertValue(ParameterName, currentValue, currentUnit, defaultUnit)
                    : UnitConverisonEngine.convert(QuantityName ?? string.Empty, currentValue, currentUnit, defaultUnit).value;
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        private static bool TryParseDoubleAnyCulture(string? s, out double value)
        {
            value = 0;
            if (string.IsNullOrWhiteSpace(s)) return false;
            if (double.TryParse(s, NumberStyles.Any, CultureInfo.CurrentCulture, out value)) return true;
            if (double.TryParse(s, NumberStyles.Any, CultureInfo.InvariantCulture, out value)) return true;
            if (double.TryParse(s.Replace(',', '.'), NumberStyles.Any, CultureInfo.InvariantCulture, out value)) return true;
            return false;
        }

        // Note: Port SetDefaultValue, SetValueAndUnit, etc., using the same logic as WinForms, 
        // ensuring you update 'LeftText' (the DP) rather than txtLeft.Text directly.
    }
}
