using Aarohi.Classes;
using AarohiWpfControls.Controls.DropDown;
using AarohiWpfControls.Controls.TextBox;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using ExtendedTextBox = AarohiWpfControls.Controls.TextBox.ExtendedTextBox;

namespace AarohiWpfControls.Helper_Classes
{
    public class WpfInputGen
    {
        public enum TextInputMode
        {
            TextBox = 0,
            ExtendedTextBox = 1
        }

        public enum LabelPlacement
        {
            Top = 0,
            Left = 1
        }

        public enum ValidationIconPlacement
        {
            InsideRight = 0,
            OutsideRight = 1
        }

        public const string ContainerStyleKey = "WpfInputGen.ContainerStyle";
        public const string LabelStyleKey = "WpfInputGen.LabelStyle";
        public const string TextBoxStyleKey = "WpfInputGen.TextBoxStyle";
        public const string ExtendedTextBoxStyleKey = "WpfInputGen.ExtendedTextBoxStyle";
        public const string DropDownStyleKey = "WpfInputGen.DropDownStyle";
        public const string CheckBoxStyleKey = "WpfInputGen.CheckBoxStyle";

        public static readonly DependencyProperty IsInvalidProperty =
            DependencyProperty.RegisterAttached(
                "IsInvalid",
                typeof(bool),
                typeof(WpfInputGen),
                new PropertyMetadata(false));

        public static bool GetIsInvalid(DependencyObject obj) => (bool)obj.GetValue(IsInvalidProperty);
        public static void SetIsInvalid(DependencyObject obj, bool value) => obj.SetValue(IsInvalidProperty, value);

        public static readonly DependencyProperty ValidationErrorProperty =
            DependencyProperty.RegisterAttached(
                "ValidationError",
                typeof(string),
                typeof(WpfInputGen),
                new PropertyMetadata(null));

        public static string? GetValidationError(DependencyObject obj) => (string?)obj.GetValue(ValidationErrorProperty);
        public static void SetValidationError(DependencyObject obj, string? value) => obj.SetValue(ValidationErrorProperty, value);

        public sealed class UiOptions
        {
            private bool _showValidationIcon = false;
            private bool _highlightInvalidControl = true;
            private string _validationIconText = "i";
            private ValidationIconPlacement _validationIconPlacement = ValidationIconPlacement.OutsideRight;

            internal Action? OnValidationOptionsChanged { get; set; }

            public LabelPlacement LabelPlacement { get; set; } = LabelPlacement.Top;
            public double LabelWidth { get; set; } = 140;
            public bool UseCheckBoxForBit { get; set; } = false;
            public Action<DynamicClass.ColumnInfo, Panel, FrameworkElement>? OnControlGenerated { get; set; }

            public bool ShowValidationIcon
            {
                get => _showValidationIcon;
                set
                {
                    if (_showValidationIcon == value) return;
                    _showValidationIcon = value;
                    OnValidationOptionsChanged?.Invoke();
                }
            }

            public bool HighlightInvalidControl
            {
                get => _highlightInvalidControl;
                set
                {
                    if (_highlightInvalidControl == value) return;
                    _highlightInvalidControl = value;
                    OnValidationOptionsChanged?.Invoke();
                }
            }

            public string ValidationIconText
            {
                get => _validationIconText;
                set
                {
                    string next = string.IsNullOrWhiteSpace(value) ? "i" : value.Trim();
                    if (string.Equals(_validationIconText, next, StringComparison.Ordinal)) return;
                    _validationIconText = next;
                    OnValidationOptionsChanged?.Invoke();
                }
            }

            public ValidationIconPlacement ValidationIconPlacement
            {
                get => _validationIconPlacement;
                set
                {
                    if (_validationIconPlacement == value) return;
                    _validationIconPlacement = value;
                    OnValidationOptionsChanged?.Invoke();
                }
            }

            public string ContainerStyleKey { get; set; } = WpfInputGen.ContainerStyleKey;
            public string LabelStyleKey { get; set; } = WpfInputGen.LabelStyleKey;
            public string TextBoxStyleKey { get; set; } = WpfInputGen.TextBoxStyleKey;
            public string ExtendedTextBoxStyleKey { get; set; } = WpfInputGen.ExtendedTextBoxStyleKey;
            public string DropDownStyleKey { get; set; } = WpfInputGen.DropDownStyleKey;
            public string CheckBoxStyleKey { get; set; } = WpfInputGen.CheckBoxStyleKey;
        }

        private sealed class ValidationIconAdorner : Adorner
        {
            private readonly Border _badge;
            private readonly TextBlock _glyph;
            private readonly VisualCollection _visuals;
            private ValidationIconPlacement _placement;

            public ValidationIconAdorner(
                FrameworkElement adornedElement,
                string errorMessage,
                string iconText,
                ValidationIconPlacement placement)
                : base(adornedElement)
            {
                IsHitTestVisible = true;
                _placement = placement;

                _glyph = new TextBlock
                {
                    Text = string.IsNullOrWhiteSpace(iconText) ? "i" : iconText,
                    Foreground = Brushes.White,
                    FontSize = 11,
                    FontWeight = FontWeights.Bold,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                    TextAlignment = TextAlignment.Center
                };

                _badge = new Border
                {
                    Width = 16,
                    Height = 16,
                    CornerRadius = new CornerRadius(8),
                    Background = new SolidColorBrush(Color.FromRgb(220, 38, 38)),
                    BorderBrush = Brushes.White,
                    BorderThickness = new Thickness(1),
                    Child = _glyph,
                    ToolTip = errorMessage,
                    Cursor = Cursors.Help,
                    SnapsToDevicePixels = true
                };

                _visuals = new VisualCollection(this) { _badge };
            }

            public void Update(string errorMessage, string iconText, ValidationIconPlacement placement)
            {
                _badge.ToolTip = errorMessage;
                _glyph.Text = string.IsNullOrWhiteSpace(iconText) ? "i" : iconText;
                if (_placement != placement)
                {
                    _placement = placement;
                    InvalidateArrange();
                }
            }

            protected override int VisualChildrenCount => _visuals.Count;
            protected override Visual GetVisualChild(int index) => _visuals[index];

            protected override Size MeasureOverride(Size constraint)
            {
                _badge.Measure(new Size(16, 16));
                return AdornedElement.RenderSize;
            }

            protected override Size ArrangeOverride(Size finalSize)
            {
                double size = 16;
                double y = Math.Max(0, (finalSize.Height - size) / 2.0);
                double x;

                if (AdornedElement is CheckBox cbx && cbx.Content == null && _placement == ValidationIconPlacement.InsideRight)
                {
                    x = Math.Min(Math.Max(0, finalSize.Width - size - 6), 22);
                }
                else if (_placement == ValidationIconPlacement.OutsideRight)
                {
                    x = finalSize.Width + 6;
                }
                else
                {
                    double rightInset = GetInsideRightInset(AdornedElement);
                    x = Math.Max(0, finalSize.Width - size - rightInset);
                }

                _badge.Arrange(new Rect(x, y, size, size));
                return finalSize;
            }

            private static double GetInsideRightInset(UIElement element)
            {
                if (element is ExtendedTextBox etb)
                {
                    bool hasUnits = etb.Items != null && etb.Items.Count > 0;
                    if (hasUnits)
                    {
                        double unitWidth = etb.UseRightWidth ? Math.Max(76, etb.RightWidth) : 90;
                        return unitWidth + 8;
                    }
                    return 8;
                }

                if (element is ComboBox || element is GeneratedOptionDropDown)
                    return 28;

                return 6;
            }
        }

        public sealed class InputTypeInfo
        {
            public string BaseType = "varchar";
            public int? MaxLen;
            public int? Precision;
            public int? Scale;

            public override string ToString()
            {
                if (MaxLen.HasValue)
                    return $"{BaseType}({MaxLen.Value})";

                if (Precision.HasValue && Scale.HasValue)
                    return $"{BaseType}({Precision.Value},{Scale.Value})";

                return BaseType ?? "varchar";
            }
        }

        public sealed class FieldMeta
        {
            public string Table = string.Empty;
            public string Column = string.Empty;
            public bool Required;
            public InputTypeInfo? TypeInfo;
            public Brush OriginalBackground = Brushes.Transparent;
            public Brush? OriginalChromeBackground;
            public Brush? OriginalChromeBorderBrush;
            public Thickness OriginalMargin;
            public object? OriginalTag;

            public string Parameter = string.Empty;
            public string Unit = string.Empty;
            public string DefaultUnit = string.Empty;
            public string SelectedUnit = string.Empty;
        }

        public sealed class Context : IDisposable
        {
            private readonly Dictionary<string, FrameworkElement> _inputs =
                new Dictionary<string, FrameworkElement>(StringComparer.OrdinalIgnoreCase);

            private readonly Dictionary<FrameworkElement, FieldMeta> _metaByControl =
                new Dictionary<FrameworkElement, FieldMeta>();

            private readonly Dictionary<FrameworkElement, string> _errorsByControl =
                new Dictionary<FrameworkElement, string>();

            private readonly Dictionary<FrameworkElement, ValidationIconAdorner> _adornersByControl =
                new Dictionary<FrameworkElement, ValidationIconAdorner>();

            private readonly Dictionary<FrameworkElement, RoutedEventHandler> _pendingAdornerLoaded =
                new Dictionary<FrameworkElement, RoutedEventHandler>();

            private readonly TextChangedEventHandler _comboTextChangedHandler;
            private readonly DataObjectPastingEventHandler _textBoxPastingHandler;
            private UiOptions _options;
            private bool _disposed;

            public bool SuppressChange { get; set; }
            public Action<string, string, string>? OnInputChanged { get; set; }
            public IReadOnlyDictionary<string, FrameworkElement> Inputs => _inputs;
            public TextInputMode TextMode { get; set; }

            public UiOptions Options
            {
                get => _options;
                set
                {
                    if (value == null) throw new ArgumentNullException(nameof(value));
                    if (ReferenceEquals(_options, value)) return;
                    if (_options != null) _options.OnValidationOptionsChanged = null;
                    _options = value;
                    _options.OnValidationOptionsChanged = RefreshValidationVisuals;
                    RefreshValidationVisuals();
                }
            }

            internal Context(TextInputMode textMode = TextInputMode.ExtendedTextBox)
            {
                TextMode = textMode;
                _options = new UiOptions { OnValidationOptionsChanged = RefreshValidationVisuals };
                _comboTextChangedHandler = ComboBox_TextChanged;
                _textBoxPastingHandler = TextBox_Pasting;
            }

            #region Lifetime

            public void Dispose()
            {
                if (_disposed) return;
                _disposed = true;

                foreach (var kv in _metaByControl.ToList())
                {
                    kv.Key.Margin = kv.Value.OriginalMargin;
                    RemoveValidationAdorner(kv.Key);
                    DetachHandlers(kv.Key);
                }

                _options.OnValidationOptionsChanged = null;
                _inputs.Clear();
                _metaByControl.Clear();
                _errorsByControl.Clear();
                _adornersByControl.Clear();
                _pendingAdornerLoaded.Clear();
            }

            #endregion

            #region Key / Meta Helpers

            private static string K(string table, string col) =>
                $"{(table ?? string.Empty).Trim()}::{(col ?? string.Empty).Trim()}";

            private bool TryGetMeta(FrameworkElement? c, out FieldMeta meta)
            {
                if (c != null && _metaByControl.TryGetValue(c, out meta!))
                    return true;

                meta = null!;
                return false;
            }

            public bool TryGetFieldMeta(FrameworkElement ctrl, out FieldMeta? meta)
            {
                if (ctrl != null && _metaByControl.TryGetValue(ctrl, out var found))
                {
                    meta = found;
                    return true;
                }

                meta = null;
                return false;
            }

            private static string GetControlValueText(FrameworkElement c)
            {
                return c switch
                {
                    ExtendedTextBox etb => etb.LeftText?.Trim() ?? string.Empty,
                    GeneratedOptionDropDown gdd => gdd.ValueText,
                    GeneratedOptionComboBox gcb => gcb.ValueText,
                    ComboBox cb => (cb.SelectedValue?.ToString() ?? cb.SelectedItem?.ToString() ?? cb.Text ?? string.Empty).Trim(),
                    TextBox tb => tb.Text?.Trim() ?? string.Empty,
                    CheckBox cbx => cbx.IsChecked?.ToString() ?? "False",
                    _ => string.Empty
                };
            }

            private static string SafeToText(object? value)
            {
                if (value == null || value == DBNull.Value)
                    return string.Empty;

                return Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty;
            }

            private static int FindComboItemIndex(ComboBox cb, string value)
            {
                value = (value ?? string.Empty).Trim();
                for (int i = 0; i < cb.Items.Count; i++)
                {
                    if (string.Equals(cb.Items[i]?.ToString()?.Trim(), value, StringComparison.OrdinalIgnoreCase))
                        return i;
                }
                return -1;
            }

            #endregion

            #region Registration / Get Controls

            public void RegisterExistingControl(
                string table,
                string col,
                FrameworkElement ctrl,
                bool required,
                string? dataType,
                string? unit,
                string? parameter,
                int? precision = null,
                int? scale = null)
            {
                RegisterExistingControl(
                    table,
                    col,
                    ctrl,
                    required,
                    dataType,
                    unit,
                    parameter,
                    defaultUnit: null,
                    selectedUnit: null,
                    precision: precision,
                    scale: scale);
            }

            public void RegisterExistingControl(
                string table,
                string col,
                FrameworkElement ctrl,
                bool required,
                string? dataType = null,
                string? unit = null,
                string? parameter = null,
                string? defaultUnit = null,
                string? selectedUnit = null,
                int? precision = null,
                int? scale = null)
            {
                if (ctrl == null)
                    return;

                string key = K(table, col);
                DetachHandlers(ctrl);

                Border? chrome = FindNamedBorder(ctrl, "ControlChrome");

                var meta = new FieldMeta
                {
                    Table = table ?? string.Empty,
                    Column = col ?? string.Empty,
                    Required = required,
                    TypeInfo = (ctrl is ExtendedTextBox || ctrl is TextBox)
                        ? BuildTypeInfo(dataType, precision, scale)
                        : null,
                    OriginalBackground = (ctrl as Control)?.Background ?? Brushes.Transparent,
                    OriginalChromeBackground = chrome?.Background,
                    OriginalChromeBorderBrush = chrome?.BorderBrush,
                    OriginalMargin = ctrl.Margin,
                    OriginalTag = ctrl.Tag,
                    Unit = unit ?? string.Empty,
                    Parameter = parameter ?? string.Empty,
                    DefaultUnit = defaultUnit ?? string.Empty,
                    SelectedUnit = string.IsNullOrWhiteSpace(selectedUnit)
                        ? (defaultUnit ?? string.Empty)
                        : selectedUnit.Trim()
                };

                _metaByControl[ctrl] = meta;
                _inputs[key] = ctrl;
                ApplyValidationIconMargin(ctrl, meta);

                if (ctrl is ExtendedTextBox etb)
                {
                    ConfigureExtendedTextBox(etb, meta);
                    AttachExtendedTextBoxHandlers(etb);
                    ValidateControl(etb);
                }
                else if (ctrl is GeneratedOptionDropDown gdd)
                {
                    AttachGeneratedOptionDropDownHandlers(gdd);
                    ValidateControl(gdd);
                }
                else if (ctrl is GeneratedOptionComboBox gcb)
                {
                    AttachComboBoxHandlers(gcb);
                    ValidateControl(gcb);
                }
                else if (ctrl is TextBox tb)
                {
                    ConfigureTextBoxForType(tb, meta.TypeInfo);
                    AttachTextBoxHandlers(tb);
                    ValidateControl(tb);
                }
                else if (ctrl is ComboBox cb)
                {
                    AttachComboBoxHandlers(cb);
                    ValidateControl(cb);
                }
                else if (ctrl is CheckBox cbx)
                {
                    AttachCheckBoxHandlers(cbx);
                    ValidateControl(cbx);
                }
            }

            public bool Unregister(string table, string col)
            {
                string key = K(table, col);
                if (!_inputs.TryGetValue(key, out var ctrl))
                    return false;

                if (_metaByControl.TryGetValue(ctrl, out var meta))
                    ctrl.Margin = meta.OriginalMargin;
                RemoveValidationAdorner(ctrl);
                DetachHandlers(ctrl);
                _inputs.Remove(key);
                _metaByControl.Remove(ctrl);
                _errorsByControl.Remove(ctrl);
                return true;
            }

            public int ClearSection(string table)
            {
                string prefix = (table ?? string.Empty).Trim() + "::";
                var keys = _inputs.Keys
                    .Where(k => k.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                    .ToList();

                foreach (string key in keys)
                {
                    if (_inputs.TryGetValue(key, out var ctrl))
                    {
                        if (_metaByControl.TryGetValue(ctrl, out var meta))
                            ctrl.Margin = meta.OriginalMargin;
                        RemoveValidationAdorner(ctrl);
                        DetachHandlers(ctrl);
                        _metaByControl.Remove(ctrl);
                        _errorsByControl.Remove(ctrl);
                    }
                    _inputs.Remove(key);
                }

                return keys.Count;
            }

            public FrameworkElement? GetControl(string table, string column) =>
                _inputs.TryGetValue(K(table, column), out var ctrl) ? ctrl : null;

            public TextBox? GetTextBox(string table, string col) =>
                GetControl(table, col) as TextBox;

            public ExtendedTextBox? GetExtendedTextBox(string table, string col) =>
                GetControl(table, col) as ExtendedTextBox;

            public ComboBox? GetComboBox(string table, string col) =>
                GetControl(table, col) as ComboBox;

            public GeneratedOptionDropDown? GetGeneratedOptionDropDown(string table, string col) =>
                GetControl(table, col) as GeneratedOptionDropDown;

            public FrameworkElement? GetDropDown(string table, string col)
            {
                var c = GetControl(table, col);
                return c is ComboBox || c is GeneratedOptionDropDown ? c : null;
            }

            public FrameworkElement? GetTextInput(string table, string col)
            {
                var c = GetControl(table, col);
                return c is TextBox || c is ExtendedTextBox ? c : null;
            }

            public FrameworkElement? GetDropDownInput(string table, string col)
            {
                var c = GetControl(table, col);
                return c is ComboBox || c is GeneratedOptionDropDown || c is ExtendedTextBox ? c : null;
            }

            #endregion

            #region Event Wiring

            private void DetachHandlers(FrameworkElement ctrl)
            {
                switch (ctrl)
                {
                    case ExtendedTextBox etb:
                        etb.LeftTextChanged -= ExtendedTextBox_LeftTextChanged;
                        etb.SelectedIndexChanged -= ExtendedTextBox_SelectedIndexChanged;
                        etb.LostFocus -= ExtendedTextBox_LostFocus;
                        break;

                    case GeneratedOptionDropDown gdd:
                        gdd.ValueChanged -= GeneratedOptionDropDown_ValueChanged;
                        break;

                    case TextBox tb:
                        tb.GotKeyboardFocus -= TextBox_GotKeyboardFocus;
                        tb.PreviewMouseLeftButtonDown -= TextBox_PreviewMouseLeftButtonDown;
                        tb.TextChanged -= TextBox_TextChanged;
                        tb.LostFocus -= TextBox_LostFocus;
                        tb.PreviewTextInput -= TextBox_PreviewTextInput_ByType;
                        DataObject.RemovePastingHandler(tb, _textBoxPastingHandler);
                        break;

                    case ComboBox cb:
                        cb.SelectionChanged -= ComboBox_SelectionChanged;
                        cb.RemoveHandler(TextBoxBase.TextChangedEvent, _comboTextChangedHandler);
                        break;

                    case CheckBox cbx:
                        cbx.Checked -= CheckBox_CheckedChanged;
                        cbx.Unchecked -= CheckBox_CheckedChanged;
                        break;
                }
            }

            private void AttachExtendedTextBoxHandlers(ExtendedTextBox etb)
            {
                etb.LeftTextChanged += ExtendedTextBox_LeftTextChanged;
                etb.SelectedIndexChanged += ExtendedTextBox_SelectedIndexChanged;
                etb.LostFocus += ExtendedTextBox_LostFocus;
            }

            private void ExtendedTextBox_LeftTextChanged(object? sender, EventArgs e)
            {
                if (SuppressChange || sender is not ExtendedTextBox etb)
                    return;

                if (TryGetMeta(etb, out var meta))
                    EnforceMaxLen(etb, meta);

                ValidateControl(etb);
                NotifyChanged(etb);
            }

            private void ExtendedTextBox_SelectedIndexChanged(object? sender, EventArgs e)
            {
                if (SuppressChange || sender is not ExtendedTextBox etb)
                    return;

                if (TryGetMeta(etb, out var meta))
                {
                    meta.SelectedUnit = etb.CurrentUnit ?? meta.SelectedUnit;
                    ApplyEngineNumberFormat(etb, meta);
                }

                ValidateControl(etb);
                NotifyChanged(etb);
            }

            private void ExtendedTextBox_LostFocus(object sender, RoutedEventArgs e)
            {
                if (sender is ExtendedTextBox etb)
                    ValidateTypeOnly(etb);
            }

            private void AttachGeneratedOptionDropDownHandlers(GeneratedOptionDropDown gdd)
            {
                gdd.ValueChanged += GeneratedOptionDropDown_ValueChanged;
            }

            private void GeneratedOptionDropDown_ValueChanged(object? sender, EventArgs e)
            {
                if (SuppressChange || sender is not GeneratedOptionDropDown gdd)
                    return;

                ValidateControl(gdd);
                NotifyChanged(gdd);
            }

            private void AttachTextBoxHandlers(TextBox tb)
            {
                tb.GotKeyboardFocus += TextBox_GotKeyboardFocus;
                tb.PreviewMouseLeftButtonDown += TextBox_PreviewMouseLeftButtonDown;
                tb.TextChanged += TextBox_TextChanged;
                tb.LostFocus += TextBox_LostFocus;
            }

            private void TextBox_GotKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
            {
                if (sender is TextBox tb && !tb.IsReadOnly)
                    tb.SelectAll();
            }

            private void TextBox_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
            {
                if (sender is TextBox tb && !tb.IsReadOnly && !tb.IsKeyboardFocusWithin)
                {
                    e.Handled = true;
                    tb.Focus();
                }
            }

            private void TextBox_TextChanged(object sender, TextChangedEventArgs e)
            {
                if (SuppressChange || sender is not TextBox tb)
                    return;

                if (TryGetMeta(tb, out var meta))
                    EnforceMaxLen(tb, meta);

                ValidateControl(tb);
                NotifyChanged(tb);
            }

            private void TextBox_LostFocus(object sender, RoutedEventArgs e)
            {
                if (sender is not TextBox tb)
                    return;

                if (TryGetMeta(tb, out var meta) && meta.TypeInfo != null)
                {
                    string raw = (tb.Text ?? string.Empty).Trim();
                    if (!string.IsNullOrWhiteSpace(raw) &&
                        WpfInputTypeHelper.ValidateValueForType(
                            raw,
                            meta.TypeInfo.BaseType,
                            meta.TypeInfo.MaxLen,
                            meta.TypeInfo.Precision,
                            meta.TypeInfo.Scale,
                            out _))
                    {
                        string formatted = FormatPlainTextBoxValue(meta, raw);
                        if (!string.Equals(tb.Text, formatted, StringComparison.Ordinal))
                        {
                            bool prev = SuppressChange;
                            SuppressChange = true;
                            try
                            {
                                tb.Text = formatted;
                            }
                            finally
                            {
                                SuppressChange = prev;
                            }
                        }
                    }
                }

                ValidateTypeOnly(tb);
            }

            private void AttachComboBoxHandlers(ComboBox cb)
            {
                cb.SelectionChanged += ComboBox_SelectionChanged;
                cb.AddHandler(TextBoxBase.TextChangedEvent, _comboTextChangedHandler);
            }

            private void ComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
            {
                if (SuppressChange || sender is not ComboBox cb)
                    return;

                ValidateControl(cb);
                NotifyChanged(cb);
            }

            private void ComboBox_TextChanged(object sender, TextChangedEventArgs e)
            {
                if (SuppressChange || sender is not ComboBox cb)
                    return;

                ValidateControl(cb);
                NotifyChanged(cb);
            }

            private void AttachCheckBoxHandlers(CheckBox cbx)
            {
                cbx.Checked += CheckBox_CheckedChanged;
                cbx.Unchecked += CheckBox_CheckedChanged;
            }

            private void CheckBox_CheckedChanged(object sender, RoutedEventArgs e)
            {
                if (SuppressChange || sender is not CheckBox cbx)
                    return;

                ValidateControl(cbx);
                NotifyChanged(cbx);
            }

            #endregion

            #region Configure by Type

            private void ConfigureExtendedTextBox(ExtendedTextBox etb, FieldMeta meta)
            {
                List<string> units = WpfInputTypeHelper.ResolveUnits(meta.Unit, meta.Parameter);

                etb.SetUnits(units);
                etb.Items = new ObservableCollection<string>(units);

                string defaultUnit = string.IsNullOrWhiteSpace(meta.DefaultUnit)
                    ? units.FirstOrDefault() ?? string.Empty
                    : meta.DefaultUnit.Trim();

                string selectedUnit = string.IsNullOrWhiteSpace(meta.SelectedUnit)
                    ? defaultUnit
                    : meta.SelectedUnit.Trim();

                meta.DefaultUnit = defaultUnit;
                meta.SelectedUnit = selectedUnit;

                etb.SetConversionContext(
                    WpfInputTypeHelper.ResolveQuantityName(meta.Column, meta.Parameter),
                    meta.Parameter,
                    defaultUnit);

                etb.AutoConvertOnUnitChange = true;
                etb.ShowConversionErrorMessageBox = true;
                etb.UseHighPrecisionConversion = true;

                if (!string.IsNullOrWhiteSpace(selectedUnit))
                    etb.SetCurrentUnit(selectedUnit, convertCurrentValue: false);

                ApplyEngineNumberFormat(etb, meta);

                etb.LeftEditable = true;

                if (meta.TypeInfo != null)
                {
                    string t = WpfInputTypeHelper.NormalizeType(meta.TypeInfo.BaseType);
                    if (WpfInputTypeHelper.IsIntegerType(t))
                    {
                        etb.LeftNumericOnly = true;
                        etb.LeftAllowDecimal = false;
                        etb.LeftAllowScientific = false;
                    }
                    else if (WpfInputTypeHelper.IsDecimalType(t))
                    {
                        etb.LeftNumericOnly = true;
                        etb.LeftAllowDecimal = true;
                        etb.LeftAllowScientific = WpfInputTypeHelper.IsFloatingPointType(t);
                    }
                    else
                    {
                        etb.LeftNumericOnly = false;
                        etb.LeftAllowScientific = false;
                    }

                    if (WpfInputTypeHelper.IsTextType(t) && meta.TypeInfo.MaxLen.HasValue && meta.TypeInfo.MaxLen.Value > 0)
                        etb.LeftMaxLength = meta.TypeInfo.MaxLen.Value;
                    else
                        etb.LeftMaxLength = 0;
                }
                else
                {
                    etb.LeftNumericOnly = false;
                    etb.LeftMaxLength = 0;
                }
            }

            private void ConfigureTextBoxForType(TextBox tb, InputTypeInfo? info)
            {
                tb.PreviewTextInput -= TextBox_PreviewTextInput_ByType;
                DataObject.RemovePastingHandler(tb, _textBoxPastingHandler);

                if (info == null)
                {
                    tb.MaxLength = 0;
                    return;
                }

                string t = WpfInputTypeHelper.NormalizeType(info.BaseType);

                if (WpfInputTypeHelper.IsTextType(t) && info.MaxLen.HasValue && info.MaxLen.Value > 0)
                    tb.MaxLength = info.MaxLen.Value;
                else
                    tb.MaxLength = 0;

                if (WpfInputTypeHelper.IsIntegerType(t) || WpfInputTypeHelper.IsDecimalType(t))
                {
                    tb.PreviewTextInput += TextBox_PreviewTextInput_ByType;
                    DataObject.AddPastingHandler(tb, _textBoxPastingHandler);
                }
            }

            private void TextBox_PreviewTextInput_ByType(object sender, TextCompositionEventArgs e)
            {
                if (sender is not TextBox tb || !TryGetMeta(tb, out var meta) || meta.TypeInfo == null)
                    return;

                if (string.IsNullOrEmpty(e.Text))
                    return;

                char ch = e.Text[0];
                if (char.IsControl(ch))
                    return;

                string t = WpfInputTypeHelper.NormalizeType(meta.TypeInfo.BaseType);
                string current = tb.Text ?? string.Empty;
                int caret = tb.SelectionStart;
                string afterReplace = tb.SelectionLength > 0
                    ? current.Remove(caret, tb.SelectionLength)
                    : current;

                if (WpfInputTypeHelper.IsIntegerType(t))
                {
                    if (char.IsDigit(ch))
                        return;

                    if (ch == '-' && caret == 0 && !afterReplace.Contains('-'))
                        return;

                    e.Handled = true;
                    return;
                }

                if (WpfInputTypeHelper.IsDecimalType(t))
                {
                    if (char.IsDigit(ch))
                        return;

                    if (ch == '-' && caret == 0 && !afterReplace.Contains('-'))
                        return;

                    if (ch == '.')
                    {
                        int expIdx = afterReplace.IndexOfAny(new[] { 'e', 'E' });
                        bool beforeExp = expIdx < 0 || caret <= expIdx;
                        if (!beforeExp || afterReplace.Contains('.'))
                            e.Handled = true;
                        return;
                    }

                    if (WpfInputTypeHelper.IsFloatingPointType(t))
                    {
                        if ((ch == 'e' || ch == 'E') && caret > 0 && !afterReplace.Contains('e') && !afterReplace.Contains('E'))
                            return;

                        if ((ch == '+' || ch == '-') && caret > 0 && (afterReplace[caret - 1] == 'e' || afterReplace[caret - 1] == 'E'))
                            return;
                    }

                    e.Handled = true;
                }
            }

            private void TextBox_Pasting(object sender, DataObjectPastingEventArgs e)
            {
                if (sender is not TextBox tb || !TryGetMeta(tb, out var meta) || meta.TypeInfo == null)
                    return;

                string t = WpfInputTypeHelper.NormalizeType(meta.TypeInfo.BaseType);
                if (!WpfInputTypeHelper.IsIntegerType(t) && !WpfInputTypeHelper.IsDecimalType(t))
                    return;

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

                string current = tb.Text ?? string.Empty;
                int caret = tb.SelectionStart;
                string candidate = current.Remove(caret, tb.SelectionLength).Insert(caret, pasted);

                bool valid;
                if (WpfInputTypeHelper.IsIntegerType(t))
                {
                    valid = long.TryParse(candidate, NumberStyles.Integer, CultureInfo.InvariantCulture, out _);
                }
                else if (WpfInputTypeHelper.IsFloatingPointType(t))
                {
                    valid = double.TryParse(candidate, NumberStyles.Float, CultureInfo.InvariantCulture, out double dv) &&
                            !double.IsNaN(dv) && !double.IsInfinity(dv);
                }
                else
                {
                    valid = decimal.TryParse(candidate, NumberStyles.Number, CultureInfo.InvariantCulture, out _);
                }

                if (!valid)
                    e.CancelCommand();
            }

            private static string? ResolvePlainTextBoxFormat(FieldMeta? meta)
            {
                if (meta?.TypeInfo == null)
                    return null;

                if (!string.IsNullOrWhiteSpace(meta.Parameter))
                {
                    string fromUnit = meta.DefaultUnit?.Trim() ?? string.Empty;
                    string toUnit = string.IsNullOrWhiteSpace(meta.SelectedUnit) ? fromUnit : meta.SelectedUnit.Trim();
                    return UnitConverisonEngine.GetNumberFormat(meta.Parameter, fromUnit, toUnit);
                }

                if (meta.TypeInfo.Scale.HasValue)
                {
                    int scale = meta.TypeInfo.Scale.Value;
                    return scale > 0 ? "0." + new string('#', scale) : "0";
                }

                return null;
            }

            private static string FormatPlainTextBoxValue(FieldMeta? meta, string raw)
            {
                if (meta?.TypeInfo == null || string.IsNullOrWhiteSpace(raw))
                    return raw;

                string t = WpfInputTypeHelper.NormalizeType(meta.TypeInfo.BaseType);
                if (!WpfInputTypeHelper.IsNumericType(t))
                    return raw;

                string? fmt = ResolvePlainTextBoxFormat(meta);
                if (string.IsNullOrWhiteSpace(fmt))
                    return raw;

                try
                {
                    if (WpfInputTypeHelper.IsIntegerType(t) &&
                        long.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out long lv))
                    {
                        return lv.ToString(fmt, CultureInfo.InvariantCulture);
                    }

                    if (WpfInputTypeHelper.IsFloatingPointType(t) &&
                        double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out double dv) &&
                        !double.IsNaN(dv) && !double.IsInfinity(dv))
                    {
                        return dv.ToString(fmt, CultureInfo.InvariantCulture);
                    }

                    if (decimal.TryParse(raw, NumberStyles.Number, CultureInfo.InvariantCulture, out decimal decv))
                    {
                        return decv.ToString(fmt, CultureInfo.InvariantCulture);
                    }
                }
                catch
                {
                    // Fallback to raw text if format string is invalid.
                }

                return raw;
            }

            private static void ApplyEngineNumberFormat(ExtendedTextBox etb, FieldMeta meta)
            {
                string fromUnit = meta.DefaultUnit?.Trim() ?? string.Empty;

                string toUnit = string.IsNullOrWhiteSpace(meta.SelectedUnit)
                    ? fromUnit
                    : meta.SelectedUnit.Trim();

                etb.NumberFormat = UnitConverisonEngine.GetNumberFormat(
                    meta.Parameter,
                    fromUnit,
                    toUnit);
            }

            #endregion

            #region Validation

            private void ValidateControl(FrameworkElement ctrl)
            {
                if (!TryGetMeta(ctrl, out var meta))
                    return;

                string raw = GetControlValueText(ctrl);

                if (meta.Required && string.IsNullOrWhiteSpace(raw))
                {
                    MarkInvalid(ctrl, "Required");
                    return;
                }

                if (!meta.Required && string.IsNullOrWhiteSpace(raw))
                {
                    ClearInvalid(ctrl);
                    return;
                }

                ValidateTypeOnly(ctrl);
            }

            public void ValidateRequiredLive(FrameworkElement c)
            {
                ValidateControl(c);
            }

            private void ValidateTypeOnly(FrameworkElement ctrl)
            {
                if (!TryGetMeta(ctrl, out var meta))
                    return;

                if (meta.TypeInfo == null)
                {
                    ClearInvalid(ctrl);
                    return;
                }

                string raw = GetControlValueText(ctrl);
                if (string.IsNullOrWhiteSpace(raw))
                {
                    if (meta.Required)
                        MarkInvalid(ctrl, "Required");
                    else
                        ClearInvalid(ctrl);

                    return;
                }

                if (!WpfInputTypeHelper.ValidateValueForType(
                    raw,
                    meta.TypeInfo.BaseType,
                    meta.TypeInfo.MaxLen,
                    meta.TypeInfo.Precision,
                    meta.TypeInfo.Scale,
                    out string msg))
                {
                    MarkInvalid(ctrl, msg);
                    return;
                }

                ClearInvalid(ctrl);
            }

            public void RefreshValidationVisuals()
            {
                foreach (var kv in _metaByControl.ToList())
                {
                    FrameworkElement ctrl = kv.Key;
                    FieldMeta meta = kv.Value;

                    ApplyValidationIconMargin(ctrl, meta);

                    if (_errorsByControl.TryGetValue(ctrl, out string? errorMsg))
                        MarkInvalid(ctrl, errorMsg);
                    else
                        ClearInvalid(ctrl);
                }
            }

            private void ApplyValidationIconMargin(FrameworkElement ctrl, FieldMeta meta)
            {
                if (Options.ShowValidationIcon && Options.ValidationIconPlacement == ValidationIconPlacement.OutsideRight)
                {
                    ctrl.Margin = new Thickness(
                        meta.OriginalMargin.Left,
                        meta.OriginalMargin.Top,
                        Math.Max(meta.OriginalMargin.Right, 24),
                        meta.OriginalMargin.Bottom);
                }
                else
                {
                    ctrl.Margin = meta.OriginalMargin;
                }
            }

            private void MarkInvalid(FrameworkElement c, string msg)
            {
                if (!TryGetMeta(c, out var meta))
                    return;

                string errorMsg = string.IsNullOrWhiteSpace(msg) ? "Invalid" : msg;
                _errorsByControl[c] = errorMsg;

                SetIsInvalid(c, true);
                SetValidationError(c, errorMsg);
                c.ToolTip = errorMsg;

                if (Options.ShowValidationIcon)
                    ShowOrUpdateValidationAdorner(c, errorMsg);
                else
                    RemoveValidationAdorner(c);

                // If the caller attached a custom XAML Style/Template with an IsInvalid trigger, let it handle visuals.
                if (HasIsInvalidTrigger(c))
                    return;

                if (!Options.HighlightInvalidControl)
                {
                    RestoreDefaultInvalidBrushes(c, meta);
                    return;
                }

                Border? chrome = FindNamedBorder(c, "ControlChrome");
                if (chrome != null)
                {
                    chrome.Background = Brushes.MistyRose;
                    chrome.BorderBrush = Brushes.IndianRed;
                    return;
                }

                if (c is Control ctrl)
                {
                    ctrl.Background = Brushes.MistyRose;
                    ctrl.BorderBrush = Brushes.IndianRed;
                }
            }

            private void ClearInvalid(FrameworkElement c)
            {
                if (!TryGetMeta(c, out var meta))
                    return;

                _errorsByControl.Remove(c);

                SetIsInvalid(c, false);
                SetValidationError(c, null);
                c.ToolTip = null;
                RemoveValidationAdorner(c);

                if (HasIsInvalidTrigger(c))
                    return;

                RestoreDefaultInvalidBrushes(c, meta);
            }

            private static void RestoreDefaultInvalidBrushes(FrameworkElement c, FieldMeta meta)
            {
                Border? chrome = FindNamedBorder(c, "ControlChrome");
                if (chrome != null)
                {
                    if (meta.OriginalChromeBackground != null)
                        chrome.Background = meta.OriginalChromeBackground;
                    else
                        chrome.SetResourceReference(Border.BackgroundProperty, "PanelBgBrush");

                    if (meta.OriginalChromeBorderBrush != null)
                        chrome.BorderBrush = meta.OriginalChromeBorderBrush;
                    else
                        chrome.SetResourceReference(Border.BorderBrushProperty, "AppBrush.Border");

                    return;
                }

                if (c is Control ctrl)
                {
                    ctrl.Background = meta.OriginalBackground;
                    ctrl.ClearValue(Control.BorderBrushProperty);
                }
            }

            private void ShowOrUpdateValidationAdorner(FrameworkElement c, string errorMsg)
            {
                if (_adornersByControl.TryGetValue(c, out var existing))
                {
                    existing.Update(errorMsg, Options.ValidationIconText, Options.ValidationIconPlacement);
                    return;
                }

                AdornerLayer? layer = AdornerLayer.GetAdornerLayer(c);
                if (layer != null)
                {
                    var adorner = new ValidationIconAdorner(c, errorMsg, Options.ValidationIconText, Options.ValidationIconPlacement);
                    layer.Add(adorner);
                    _adornersByControl[c] = adorner;
                    return;
                }

                if (!_pendingAdornerLoaded.ContainsKey(c))
                {
                    RoutedEventHandler? handler = null;
                    handler = (_, _) =>
                    {
                        c.Loaded -= handler;
                        _pendingAdornerLoaded.Remove(c);
                        if (Options.ShowValidationIcon && _errorsByControl.TryGetValue(c, out string? latestError))
                            ShowOrUpdateValidationAdorner(c, latestError);
                    };
                    _pendingAdornerLoaded[c] = handler;
                    c.Loaded += handler;
                }
            }

            private void RemoveValidationAdorner(FrameworkElement c)
            {
                if (_pendingAdornerLoaded.TryGetValue(c, out var handler))
                {
                    c.Loaded -= handler;
                    _pendingAdornerLoaded.Remove(c);
                }

                if (_adornersByControl.TryGetValue(c, out var adorner))
                {
                    AdornerLayer? layer = AdornerLayer.GetAdornerLayer(c);
                    layer?.Remove(adorner);
                    _adornersByControl.Remove(c);
                }
            }

            private static bool HasIsInvalidTrigger(FrameworkElement element)
            {
                Style? style = element.Style;
                while (style != null)
                {
                    foreach (TriggerBase tb in style.Triggers)
                    {
                        if (tb is Trigger t && t.Property == IsInvalidProperty)
                            return true;
                    }
                    style = style.BasedOn;
                }

                if (element is Control ctrl && ctrl.Template != null)
                {
                    foreach (TriggerBase tb in ctrl.Template.Triggers)
                    {
                        if (tb is Trigger t && t.Property == IsInvalidProperty)
                            return true;
                    }
                }

                return false;
            }

            private static Border? FindNamedBorder(DependencyObject root, string name)
            {
                if (root == null)
                    return null;

                if (root is Border border && string.Equals(border.Name, name, StringComparison.Ordinal))
                    return border;

                int childCount = VisualTreeHelper.GetChildrenCount(root);
                for (int i = 0; i < childCount; i++)
                {
                    Border? match = FindNamedBorder(VisualTreeHelper.GetChild(root, i), name);
                    if (match != null)
                        return match;
                }

                return null;
            }

            private void NotifyChanged(FrameworkElement ctrl)
            {
                if (TryGetMeta(ctrl, out var meta))
                    OnInputChanged?.Invoke(meta.Table, meta.Column, GetControlValueText(ctrl));
            }

            public bool ValidateAllRequired()
            {
                bool ok = true;

                foreach (FrameworkElement ctrl in _inputs.Values)
                {
                    if (ctrl == null) continue;
                    ValidateControl(ctrl);
                    if (_errorsByControl.ContainsKey(ctrl))
                        ok = false;
                }

                return ok;
            }

            public IReadOnlyList<(string Table, string Column, string Error)> GetValidationErrors()
            {
                var errors = new List<(string Table, string Column, string Error)>();
                foreach (var kv in _errorsByControl)
                {
                    if (TryGetMeta(kv.Key, out var meta))
                        errors.Add((meta.Table, meta.Column, kv.Value));
                }
                return errors;
            }

            public bool ValidateAll(out List<(string Table, string Column, string Error)> errors)
            {
                bool ok = ValidateAllRequired();
                errors = GetValidationErrors().ToList();
                return ok;
            }

            #endregion

            #region Rule Firing

            public bool FireRule(string table, string col)
            {
                if (OnInputChanged == null) return false;

                if (!_inputs.TryGetValue(K(table, col), out var c) || c == null)
                    return false;

                bool prev = SuppressChange;
                try
                {
                    SuppressChange = false;
                    NotifyChanged(c);
                    return true;
                }
                finally
                {
                    SuppressChange = prev;
                }
            }

            public void FireRulesInOrder(string table, params IEnumerable<string>[] candidateLists)
            {
                if (candidateLists == null || candidateLists.Length == 0) return;

                foreach (var list in candidateLists)
                {
                    if (list == null) continue;

                    foreach (var col in list)
                    {
                        if (string.IsNullOrWhiteSpace(col)) continue;

                        if (_inputs.ContainsKey(K(table, col)))
                        {
                            FireRule(table, col);
                            break;
                        }
                    }
                }
            }

            public void FireRulesForAllFilled(string table, bool onlyFilled = true)
            {
                if (OnInputChanged == null) return;

                string prefix = (table ?? string.Empty).Trim() + "::";
                bool prev = SuppressChange;
                try
                {
                    SuppressChange = false;

                    foreach (var kv in _inputs)
                    {
                        if (!kv.Key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                            continue;

                        var ctrl = kv.Value;
                        if (ctrl == null) continue;

                        string val = GetControlValueText(ctrl);
                        if (onlyFilled && string.IsNullOrWhiteSpace(val))
                            continue;

                        NotifyChanged(ctrl);
                    }
                }
                finally
                {
                    SuppressChange = prev;
                }
            }

            #endregion

            #region Get / Set Values

            public object GetValueObject(string table, string col)
            {
                if (!_inputs.TryGetValue(K(table, col), out var c) || c == null)
                    return DBNull.Value;

                if (c is CheckBox cbx)
                {
                    return cbx.IsChecked.HasValue
                        ? cbx.IsChecked.Value
                        : (cbx.IsThreeState ? DBNull.Value : false);
                }

                if (!TryGetMeta(c, out var meta) || meta.TypeInfo == null)
                {
                    string plainRaw = GetControlValueText(c);
                    return string.IsNullOrWhiteSpace(plainRaw) ? DBNull.Value : plainRaw;
                }

                string t = WpfInputTypeHelper.NormalizeType(meta.TypeInfo.BaseType);
                string raw = GetControlValueText(c);

                if (string.IsNullOrWhiteSpace(raw))
                    return DBNull.Value;

                if (c is ExtendedTextBox etb && WpfInputTypeHelper.IsNumericType(t))
                {
                    bool hasUnitContext =
                        !string.IsNullOrWhiteSpace(etb.QuantityName) &&
                        !string.IsNullOrWhiteSpace(etb.DefaultUnit) &&
                        !string.IsNullOrWhiteSpace(etb.CurrentUnit);

                    if (hasUnitContext && etb.TryGetBothValues(
                            out _,
                            out _,
                            out double defaultValue,
                            out _,
                            out _))
                    {
                        raw = defaultValue.ToString(CultureInfo.InvariantCulture);
                    }
                    else
                    {
                        raw = GetControlValueText(c);
                    }
                }

                return WpfInputTypeHelper.ConvertToSqlObject(raw, meta.TypeInfo.BaseType, meta.TypeInfo.Scale);
            }

            public bool SetTextBoxValue(string table, string col, string? value, bool triggerRules)
            {
                var ctrl = GetTextInput(table, col);
                if (ctrl == null) return false;

                string newVal = value ?? string.Empty;

                bool prev = SuppressChange;
                SuppressChange = true;
                try
                {
                    switch (ctrl)
                    {
                        case ExtendedTextBox etb:
                            bool numericMode = false;
                            if (TryGetMeta(etb, out var m) && m.TypeInfo != null)
                            {
                                string sqlType = WpfInputTypeHelper.NormalizeType(m.TypeInfo.BaseType);
                                numericMode = WpfInputTypeHelper.IsNumericType(sqlType);
                            }

                            etb.SetLeftTextRaw(newVal, numericMode: numericMode, treatNumericAsDefaultUnit: true);
                            break;

                        case TextBox tb:
                            TryGetMeta(tb, out var tbMeta);
                            tb.Text = FormatPlainTextBoxValue(tbMeta, newVal);
                            tb.SelectionStart = tb.Text.Length;
                            break;

                        default:
                            return false;
                    }
                }
                finally
                {
                    SuppressChange = prev;
                }

                if (TryGetMeta(ctrl, out var meta))
                {
                    if (ctrl is ExtendedTextBox x1) EnforceMaxLen(x1, meta);
                    if (ctrl is TextBox x2) EnforceMaxLen(x2, meta);
                }

                ValidateControl(ctrl);
                if (triggerRules) NotifyChanged(ctrl);
                return true;
            }

            public bool SetComboValue(string table, string col, string? value, bool triggerRules)
            {
                var ctrl = GetDropDownInput(table, col);
                if (ctrl == null) return false;

                string newVal = (value ?? string.Empty).Trim();

                bool prev = SuppressChange;
                SuppressChange = true;
                try
                {
                    switch (ctrl)
                    {
                        case GeneratedOptionComboBox gcb:
                            gcb.SetInitialValue(newVal);
                            break;

                        case ComboBox cb:
                            int idx = FindComboItemIndex(cb, newVal);
                            if (idx >= 0)
                                cb.SelectedIndex = idx;
                            else if (cb.IsEditable)
                                cb.Text = newVal;
                            else
                                cb.SelectedIndex = -1;
                            break;

                        case GeneratedOptionDropDown gdd:
                            gdd.SetInitialValue(newVal);
                            break;

                        case ExtendedTextBox etb:
                            if (!etb.SetCurrentUnit(newVal, convertCurrentValue: true))
                                return false;
                            if (TryGetMeta(etb, out var meta))
                            {
                                meta.SelectedUnit = etb.CurrentUnit ?? newVal;
                                ApplyEngineNumberFormat(etb, meta);
                            }
                            break;

                        default:
                            return false;
                    }
                }
                finally
                {
                    SuppressChange = prev;
                }

                ValidateControl(ctrl);
                if (triggerRules) NotifyChanged(ctrl);
                return true;
            }

            public object? GetAnyValue(string table, string col)
            {
                var ctrl = GetControl(table, col);
                if (ctrl == null)
                    return null;

                return ctrl switch
                {
                    ExtendedTextBox etb => etb.LeftText ?? string.Empty,
                    TextBox tb => tb.Text ?? string.Empty,
                    GeneratedOptionDropDown gdd => gdd.ValueText,
                    GeneratedOptionComboBox gcb => gcb.ValueText,
                    ComboBox cb => cb.SelectedValue ?? cb.SelectedItem?.ToString() ?? cb.Text ?? string.Empty,
                    CheckBox cbx => cbx.IsChecked ?? false,
                    _ => GetControlValueText(ctrl)
                };
            }

            public bool SetAnyValue(string table, string col, object? value, bool triggerRules = false)
            {
                string s = SafeToText(value);
                var ctrl = GetControl(table, col);
                if (ctrl == null)
                    return false;

                if (ctrl is ComboBox || ctrl is GeneratedOptionDropDown)
                    return SetComboValue(table, col, s, triggerRules);

                if (ctrl is TextBox || ctrl is ExtendedTextBox)
                    return SetTextBoxValue(table, col, s, triggerRules);

                return SetValue(table, col, value, validate: true, notify: triggerRules);
            }

            public string GetValue(string table, string column)
            {
                string key = K(table, column);

                if (_inputs.TryGetValue(key, out FrameworkElement? ctrl) && ctrl != null)
                    return GetValueTextInDefaultUnit(ctrl);

                return string.Empty;
            }

            public bool TryGetValue(string table, string column, out string value)
            {
                value = string.Empty;
                string key = K(table, column);

                if (!_inputs.TryGetValue(key, out FrameworkElement? ctrl) || ctrl == null)
                    return false;

                value = GetValueTextInDefaultUnit(ctrl);
                return true;
            }

            public Dictionary<string, string> GetAllValues()
            {
                var values = new Dictionary<string, string>();

                foreach (var item in _inputs)
                {
                    FrameworkElement ctrl = item.Value;
                    if (TryGetMeta(ctrl, out FieldMeta meta))
                        values[$"{meta.Table}.{meta.Column}"] = GetValueTextInDefaultUnit(ctrl);
                    else
                        values[item.Key] = GetValueTextInDefaultUnit(ctrl);
                }

                return values;
            }

            public bool SetValue(
                string table,
                string column,
                object? value,
                bool validate = true,
                bool notify = true)
            {
                string key = K(table, column);

                if (!_inputs.TryGetValue(key, out FrameworkElement? ctrl) || ctrl == null)
                    return false;

                bool oldSuppress = SuppressChange;
                try
                {
                    SuppressChange = true;
                    TryGetMeta(ctrl, out FieldMeta? meta);

                    SetControlValueText(ctrl, value, meta);

                    if (meta != null)
                    {
                        if (ctrl is ExtendedTextBox etb) EnforceMaxLen(etb, meta);
                        else if (ctrl is TextBox tb) EnforceMaxLen(tb, meta);
                    }

                    if (validate)
                        ValidateControl(ctrl);

                    if (notify)
                        NotifyChanged(ctrl);

                    return true;
                }
                finally
                {
                    SuppressChange = oldSuppress;
                }
            }

            private static void SetControlValueText(
                FrameworkElement ctrl,
                object? value,
                FieldMeta? meta = null)
            {
                string text = SafeToText(value);

                switch (ctrl)
                {
                    case ExtendedTextBox etb:
                        bool numericMode = meta?.TypeInfo != null &&
                            WpfInputTypeHelper.IsNumericType(WpfInputTypeHelper.NormalizeType(meta.TypeInfo.BaseType));
                        etb.SetLeftTextRaw(text, numericMode: numericMode, treatNumericAsDefaultUnit: true);
                        break;

                    case TextBox tb:
                        tb.Text = FormatPlainTextBoxValue(meta, text);
                        break;

                    case GeneratedOptionComboBox gcb:
                        gcb.SetInitialValue(text);
                        break;

                    case ComboBox cb:
                        SetComboBoxValue(cb, text);
                        break;

                    case CheckBox cbx:
                        cbx.IsChecked = WpfInputTypeHelper.TryParseBit(text, out bool b) && b;
                        break;

                    case GeneratedOptionDropDown gdd:
                        gdd.SetInitialValue(text);
                        break;
                }
            }

            private string GetValueTextInDefaultUnit(FrameworkElement ctrl)
            {
                string displayedText = GetControlValueText(ctrl);

                if (ctrl is not ExtendedTextBox etb ||
                    !TryGetMeta(ctrl, out FieldMeta meta) ||
                    string.IsNullOrWhiteSpace(displayedText))
                {
                    return displayedText;
                }

                if (etb.TryGetBothValues(out _, out _, out double defaultValue, out _, out _))
                    return defaultValue.ToString("0.##########", CultureInfo.InvariantCulture);

                return displayedText;
            }

            private static void SetComboBoxValue(ComboBox cb, string text)
            {
                if (cb == null)
                    return;

                int idx = FindComboItemIndex(cb, text);
                if (idx >= 0)
                {
                    cb.SelectedIndex = idx;
                    return;
                }

                cb.Text = text;
            }

            #endregion

            #region Max Length

            private void EnforceMaxLen(ExtendedTextBox etb, FieldMeta meta)
            {
                int? max = meta.TypeInfo?.MaxLen;
                if (!max.HasValue || max.Value <= 0) return;

                string t = etb.LeftText ?? string.Empty;
                if (t.Length <= max.Value) return;

                bool prev = SuppressChange;
                SuppressChange = true;
                try
                {
                    etb.LeftText = t.Substring(0, max.Value);
                }
                finally
                {
                    SuppressChange = prev;
                }
            }

            private void EnforceMaxLen(TextBox tb, FieldMeta meta)
            {
                int? max = meta.TypeInfo?.MaxLen;
                if (!max.HasValue || max.Value <= 0) return;

                string t = tb.Text ?? string.Empty;
                if (t.Length <= max.Value) return;

                bool prev = SuppressChange;
                SuppressChange = true;
                try
                {
                    tb.Text = t.Substring(0, max.Value);
                    tb.SelectionStart = tb.Text.Length;
                }
                finally
                {
                    SuppressChange = prev;
                }
            }

            #endregion

            #region UI Generator

            public bool SetFieldReadOnly(string table, string col, bool readOnly)
            {
                var ctrl = GetControl(table, col);
                if (ctrl == null)
                    return false;

                ApplyReadOnlyState(ctrl, readOnly);
                return true;
            }

            public int SetSectionReadOnly(string table, bool readOnly)
            {
                string prefix = (table ?? string.Empty).Trim() + "::";
                int count = 0;

                foreach (var kv in _inputs)
                {
                    if (!kv.Key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) || kv.Value == null)
                        continue;

                    ApplyReadOnlyState(kv.Value, readOnly);
                    count++;
                }

                return count;
            }

            private static void ApplyReadOnlyState(FrameworkElement ctrl, bool readOnly)
            {
                switch (ctrl)
                {
                    case ExtendedTextBox etb:
                        etb.LeftEditable = !readOnly;
                        break;

                    case TextBox tb:
                        tb.IsReadOnly = readOnly;
                        break;

                    default:
                        ctrl.IsEnabled = !readOnly;
                        break;
                }
            }

            public void BuildSection(
                string table,
                List<DynamicClass.ColumnInfo> cols,
                Panel host,
                bool skipPumpModelCols = false,
                bool skipSetCols = false,
                string titleResourceKey = "TextBrush")
            {
                BuildSection(
                    table,
                    cols,
                    host,
                    skipPumpModelCols,
                    skipSetCols,
                    titleResourceKey,
                    onlyGroup: null,
                    excludeColumns: null);
            }

            public void BuildSection(
                string table,
                List<DynamicClass.ColumnInfo> cols,
                Panel host,
                bool skipPumpModelCols,
                bool skipSetCols,
                string titleResourceKey,
                string? onlyGroup,
                IEnumerable<string>? excludeColumns = null)
            {
                if (cols == null || host == null)
                    return;

                HashSet<string>? excluded = excludeColumns != null
                    ? new HashSet<string>(excludeColumns.Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x.Trim()), StringComparer.OrdinalIgnoreCase)
                    : null;

                List<FrameworkElement> controls = new List<FrameworkElement>();

                foreach (var col in cols)
                {
                    if (col == null)
                        continue;

                    if (string.Equals(col.Group?.Trim(), "Hidden", StringComparison.OrdinalIgnoreCase))
                        continue;

                    if (!string.IsNullOrWhiteSpace(onlyGroup) &&
                        !string.Equals(col.Group?.Trim(), onlyGroup.Trim(), StringComparison.OrdinalIgnoreCase))
                        continue;

                    if (excluded != null && excluded.Contains(col.Name))
                        continue;

                    if (skipPumpModelCols)
                    {
                        if (col.Name.Equals("ModelId", StringComparison.OrdinalIgnoreCase) ||
                            col.Name.Equals("CreatedAt", StringComparison.OrdinalIgnoreCase) ||
                            col.Name.Equals("UpdatedAt", StringComparison.OrdinalIgnoreCase) ||
                            col.Name.Equals("IsActive", StringComparison.OrdinalIgnoreCase) ||
                            col.Name.Equals("ModelName", StringComparison.OrdinalIgnoreCase))
                        {
                            continue;
                        }
                    }

                    if (skipSetCols)
                    {
                        if (col.Name.Equals("Id", StringComparison.OrdinalIgnoreCase) ||
                            col.Name.Equals("Set_Name", StringComparison.OrdinalIgnoreCase))
                        {
                            continue;
                        }
                    }

                    string name = string.IsNullOrEmpty(col.DisplayName) ? col.Name : col.DisplayName;
                    string unit = string.IsNullOrEmpty(col.Unit) ? string.Empty : col.Unit;
                    string parameter = string.IsNullOrEmpty(col.Parameter) ? string.Empty : col.Parameter;
                    string dt = string.IsNullOrWhiteSpace(col.DataType) ? "varchar" : col.DataType;

                    int? precision = col.Precision;
                    int? scale = col.Scale;

                    List<string> unitList = WpfInputTypeHelper.ResolveUnits(unit, parameter);
                    string resolvedUnit = string.Join(",", unitList);

                    string defaultUnit = string.IsNullOrWhiteSpace(col.DefaultUnit)
                        ? unitList.FirstOrDefault() ?? string.Empty
                        : col.DefaultUnit.Trim();

                    string selectedUnit = string.IsNullOrWhiteSpace(col.LastUsedUnit)
                        ? defaultUnit
                        : col.LastUsedUnit.Trim();

                    object? defaultValue = col.DefaultValue;
                    bool required = col.IsRequired == true || !col.Nullable;

                    FrameworkElement p = GenerateInput(
                        table: table,
                        colName: col.Name,
                        inputName: name,
                        unit: resolvedUnit,
                        defUnit: defaultUnit,
                        selUnit: selectedUnit,
                        parameter: parameter,
                        required: required,
                        titleResourceKey: titleResourceKey,
                        dataType: dt,
                        precision: precision,
                        scale: scale,
                        opt: col.HasOptions ? col.Options : null,
                        defaultValue: defaultValue,
                        column: col,
                        resourceHost: host);

                    controls.Add(p);
                }

                foreach (var ctrl in controls)
                    host.Children.Add(ctrl);
            }

            public string GetBrushName(Brush brush)
            {
                if (brush is SolidColorBrush solidBrush)
                {
                    var property = typeof(Brushes).GetProperties()
                        .FirstOrDefault(p => ((SolidColorBrush)p.GetValue(null)!).Color == solidBrush.Color);

                    return property?.Name ?? "Custom Color";
                }

                return "Not a SolidColorBrush";
            }

            public FrameworkElement Gen(
                string table,
                string colName,
                string inputName,
                string unit,
                string defUnit,
                string selUnit,
                string parameter,
                bool required,
                string titleResourceKey,
                string dataType = "varchar",
                int? precision = null,
                int? scale = null,
                string[]? opt = null,
                object? defaultValue = null) =>
                GenerateInput(table, colName, inputName, unit, defUnit, selUnit, parameter, required,
                    titleResourceKey, dataType, precision, scale, opt, defaultValue, column: null, resourceHost: null);

            private static bool TryApplyStyle(FrameworkElement element, FrameworkElement? resourceHost, string? styleKey)
            {
                if (string.IsNullOrWhiteSpace(styleKey))
                    return false;

                object? res = resourceHost?.TryFindResource(styleKey) ?? Application.Current?.TryFindResource(styleKey);
                if (res is Style style && (style.TargetType == null || style.TargetType.IsInstanceOfType(element)))
                {
                    element.Style = style;
                    return true;
                }

                return false;
            }

            private FrameworkElement GenerateInput(
                string table,
                string colName,
                string inputName,
                string unit,
                string defUnit,
                string selUnit,
                string parameter,
                bool required,
                string titleResourceKey,
                string dataType,
                int? precision,
                int? scale,
                string[]? opt,
                object? defaultValue,
                DynamicClass.ColumnInfo? column,
                FrameworkElement? resourceHost)
            {
                Panel panel;
                if (Options.LabelPlacement == LabelPlacement.Left)
                {
                    var grid = new Grid
                    {
                        HorizontalAlignment = HorizontalAlignment.Stretch
                    };
                    grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Options.LabelWidth) });
                    grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                    panel = grid;
                }
                else
                {
                    panel = new StackPanel
                    {
                        HorizontalAlignment = HorizontalAlignment.Stretch
                    };
                }

                if (!TryApplyStyle(panel, resourceHost, Options.ContainerStyleKey))
                    panel.Margin = new Thickness(10, 8, 10, 8);

                TextBlock label = new TextBlock
                {
                    Text = GeneratedInputLabelEditor.FormatLabel(inputName, required)
                };

                if (!TryApplyStyle(label, resourceHost, Options.LabelStyleKey))
                {
                    label.FontWeight = FontWeights.SemiBold;
                    label.FontSize = 13;
                    label.Opacity = 0.85;
                    label.Margin = Options.LabelPlacement == LabelPlacement.Left
                        ? new Thickness(4, 0, 10, 0)
                        : new Thickness(4, 0, 0, 6);
                    if (Options.LabelPlacement == LabelPlacement.Left)
                        label.VerticalAlignment = VerticalAlignment.Center;

                    label.SetResourceReference(TextBlock.ForegroundProperty, titleResourceKey);
                }

                if (column != null)
                    GeneratedInputLabelEditor.Attach(label, DynamicDatabaseTable.DefaultSchema, table, column);

                if (Options.LabelPlacement == LabelPlacement.Left)
                    Grid.SetColumn(label, 0);

                panel.Children.Add(label);

                double controlHeight = 38;
                FrameworkElement generatedControl;

                if (opt != null)
                {
                    GeneratedOptionDropDown cb = new GeneratedOptionDropDown
                    {
                        HorizontalAlignment = HorizontalAlignment.Stretch
                    };

                    if (!TryApplyStyle(cb, resourceHost, Options.DropDownStyleKey))
                        cb.Height = controlHeight;

                    cb.SetOptions(opt);
                    cb.SetInitialValue(defaultValue);

                    if (Options.LabelPlacement == LabelPlacement.Left)
                        Grid.SetColumn(cb, 1);

                    panel.Children.Add(cb);
                    RegisterExistingControl(
                        table,
                        colName,
                        cb,
                        required,
                        dataType: null,
                        unit: unit,
                        parameter: parameter,
                        defaultUnit: defUnit,
                        selectedUnit: selUnit,
                        precision: precision,
                        scale: scale);
                    generatedControl = cb;
                }
                else if (Options.UseCheckBoxForBit && WpfInputTypeHelper.NormalizeType(dataType) == "bit")
                {
                    CheckBox cbx = new CheckBox
                    {
                        IsChecked = WpfInputTypeHelper.TryParseBit(SafeToText(defaultValue), out bool b) && b
                    };

                    if (!TryApplyStyle(cbx, resourceHost, Options.CheckBoxStyleKey))
                    {
                        cbx.VerticalAlignment = VerticalAlignment.Center;
                        cbx.Margin = new Thickness(2, 4, 0, 4);
                    }

                    if (Options.LabelPlacement == LabelPlacement.Left)
                        Grid.SetColumn(cbx, 1);

                    panel.Children.Add(cbx);
                    RegisterExistingControl(
                        table,
                        colName,
                        cbx,
                        required,
                        dataType,
                        unit,
                        parameter,
                        defUnit,
                        selUnit,
                        precision,
                        scale);
                    generatedControl = cbx;
                }
                else if (TextMode == TextInputMode.TextBox)
                {
                    TextBox tb = new TextBox
                    {
                        Text = SafeToText(defaultValue),
                        HorizontalAlignment = HorizontalAlignment.Stretch
                    };

                    if (!TryApplyStyle(tb, resourceHost, Options.TextBoxStyleKey))
                    {
                        tb.Height = controlHeight;
                        tb.VerticalContentAlignment = VerticalAlignment.Center;
                        tb.Padding = new Thickness(8, 0, 5, 0);
                        tb.SetResourceReference(TextBox.BackgroundProperty, "PanelBgBrush");
                        tb.SetResourceReference(TextBox.ForegroundProperty, "TextBrush");
                    }

                    if (Options.LabelPlacement == LabelPlacement.Left)
                        Grid.SetColumn(tb, 1);

                    panel.Children.Add(tb);

                    RegisterExistingControl(
                        table,
                        colName,
                        tb,
                        required,
                        dataType,
                        unit,
                        parameter,
                        defUnit,
                        selUnit,
                        precision,
                        scale);

                    if (defaultValue != null && defaultValue != DBNull.Value)
                    {
                        SetValue(
                            table,
                            colName,
                            defaultValue,
                            validate: true,
                            notify: false);
                    }
                    generatedControl = tb;
                }
                else
                {
                    List<string> units = WpfInputTypeHelper.ResolveUnits(unit, parameter);
                    string actualDefaultUnit = string.IsNullOrWhiteSpace(defUnit)
                        ? units.FirstOrDefault() ?? string.Empty
                        : defUnit.Trim();
                    string actualSelectedUnit = string.IsNullOrWhiteSpace(selUnit)
                        ? actualDefaultUnit
                        : selUnit.Trim();

                    ExtendedTextBox etb = new ExtendedTextBox
                    {
                        HorizontalAlignment = HorizontalAlignment.Stretch
                    };

                    if (!TryApplyStyle(etb, resourceHost, Options.ExtendedTextBoxStyleKey))
                        etb.Height = controlHeight;

                    if (Options.LabelPlacement == LabelPlacement.Left)
                        Grid.SetColumn(etb, 1);

                    panel.Children.Add(etb);

                    RegisterExistingControl(
                        table,
                        colName,
                        etb,
                        required,
                        dataType,
                        string.Join(",", units),
                        parameter,
                        actualDefaultUnit,
                        actualSelectedUnit,
                        precision,
                        scale);

                    if (defaultValue != null && defaultValue != DBNull.Value)
                    {
                        SetValue(
                            table,
                            colName,
                            defaultValue,
                            validate: true,
                            notify: false);
                    }
                    generatedControl = etb;
                }

                if (column != null)
                    Options.OnControlGenerated?.Invoke(column, panel, generatedControl);

                return panel;
            }

            #endregion

            #region Last Used Unit Save

            public int SaveLastUsedUnits(DynamicClass dc, string? onlyTable = null)
            {
                if (dc == null)
                    throw new ArgumentNullException(nameof(dc));

                int updatedCount = 0;
                string targetTable = string.IsNullOrWhiteSpace(onlyTable) ? dc.Table : onlyTable;

                foreach (var kv in _metaByControl)
                {
                    if (kv.Key is not ExtendedTextBox etb)
                        continue;

                    FieldMeta meta = kv.Value;
                    if (meta == null)
                        continue;

                    if (string.IsNullOrWhiteSpace(meta.Column) || string.IsNullOrWhiteSpace(meta.Table))
                        continue;

                    if (!string.Equals(meta.Table, targetTable, StringComparison.OrdinalIgnoreCase))
                        continue;

                    string newLastUsedUnit = (etb.CurrentUnit ?? string.Empty).Trim();
                    if (string.IsNullOrWhiteSpace(newLastUsedUnit))
                        continue;

                    dc.SetLastUsedUnit(meta.Column, newLastUsedUnit);
                    updatedCount++;
                }

                return updatedCount;
            }

            public bool SaveLastUsedUnit(string table, string col, DynamicClass dc)
            {
                if (dc == null)
                    throw new ArgumentNullException(nameof(dc));

                var ctrl = GetExtendedTextBox(table, col);
                if (ctrl == null)
                    return false;

                string newLastUsedUnit = (ctrl.CurrentUnit ?? string.Empty).Trim();
                if (string.IsNullOrWhiteSpace(newLastUsedUnit))
                    return false;

                dc.SetLastUsedUnit(col, newLastUsedUnit);
                return true;
            }

            #endregion

            #region Type Parsing Helpers

            private static InputTypeInfo? BuildTypeInfo(string? dt, int? p, int? s)
            {
                var parsed = WpfInputTypeHelper.BuildTypeInfo(dt, p, s);
                if (parsed == null)
                    return null;

                return new InputTypeInfo
                {
                    BaseType = parsed.BaseType,
                    MaxLen = parsed.MaxLen,
                    Precision = parsed.Precision,
                    Scale = parsed.Scale
                };
            }

            #endregion
        }

        public static Context CreateContext(TextInputMode textMode = TextInputMode.ExtendedTextBox)
        {
            return new Context(textMode);
        }
    }
}
