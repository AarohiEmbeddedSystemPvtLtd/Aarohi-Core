using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace Aarohi.Classes.Healper
{
    /// <summary>
    /// Shared SQL type parsing, value validation, and unit-resolution helpers
    /// used by both WinForms <see cref="InputGen"/> and WPF <c>WpfInputGen</c>.
    /// </summary>
    public static class InputTypeHelper
    {
        public sealed class ParsedTypeInfo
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

        public static ParsedTypeInfo? BuildTypeInfo(string? dataType, int? precision, int? scale)
        {
            if (string.IsNullOrWhiteSpace(dataType))
                return null;

            ParsedTypeInfo info = ParseSqlType(dataType);

            if (precision.HasValue)
                info.Precision = precision.Value;

            if (scale.HasValue)
                info.Scale = scale.Value;

            return info;
        }

        public static ParsedTypeInfo ParseSqlType(string dataType)
        {
            string dt = NormalizeType(dataType);

            var mMax = Regex.Match(dt, @"^(n?varchar)\s*\(\s*max\s*\)$", RegexOptions.IgnoreCase);
            if (mMax.Success)
            {
                return new ParsedTypeInfo
                {
                    BaseType = mMax.Groups[1].Value.ToLowerInvariant(),
                    MaxLen = null
                };
            }

            var mText = Regex.Match(dt, @"^(n?varchar|n?char|binary|varbinary)\s*\(\s*(\d+)\s*\)$", RegexOptions.IgnoreCase);
            if (mText.Success)
            {
                return new ParsedTypeInfo
                {
                    BaseType = mText.Groups[1].Value.ToLowerInvariant(),
                    MaxLen = int.Parse(mText.Groups[2].Value, CultureInfo.InvariantCulture)
                };
            }

            var mDec = Regex.Match(dt, @"^(decimal|numeric)\s*\(\s*(\d+)\s*,\s*(\d+)\s*\)$", RegexOptions.IgnoreCase);
            if (mDec.Success)
            {
                return new ParsedTypeInfo
                {
                    BaseType = mDec.Groups[1].Value.ToLowerInvariant(),
                    Precision = int.Parse(mDec.Groups[2].Value, CultureInfo.InvariantCulture),
                    Scale = int.Parse(mDec.Groups[3].Value, CultureInfo.InvariantCulture)
                };
            }

            return new ParsedTypeInfo { BaseType = dt };
        }

        public static string NormalizeType(string? dataType) =>
            (dataType ?? "varchar").Trim().ToLowerInvariant();

        public static bool IsIntegerType(string t) =>
            t == "int" || t == "bigint" || t == "smallint" || t == "tinyint";

        public static bool IsDecimalType(string t) =>
            t == "decimal" || t == "numeric" || t == "float" || t == "real" || t == "money" || t == "smallmoney";

        public static bool IsNumericType(string t) =>
            IsIntegerType(t) || IsDecimalType(t);

        public static bool IsFloatingPointType(string t) =>
            t == "float" || t == "real";

        public static bool IsTextType(string t) =>
            t == "varchar" || t == "nvarchar" || t == "char" || t == "nchar" || t == "text" || t == "ntext";

        public static bool IsDateType(string t) =>
            t == "date" || t == "datetime" || t == "datetime2" || t == "smalldatetime" || t == "time";

        public static bool TryParseBit(string raw, out bool value)
        {
            string x = (raw ?? string.Empty).Trim();

            if (x == "1" || x.Equals("true", StringComparison.OrdinalIgnoreCase) || x.Equals("yes", StringComparison.OrdinalIgnoreCase))
            {
                value = true;
                return true;
            }

            if (x == "0" || x.Equals("false", StringComparison.OrdinalIgnoreCase) || x.Equals("no", StringComparison.OrdinalIgnoreCase))
            {
                value = false;
                return true;
            }

            value = false;
            return false;
        }

        public static bool TryValidateInteger(string raw, string sqlType, out string message)
        {
            message = string.Empty;

            if (!long.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out long lv))
            {
                message = "Enter a valid integer";
                return false;
            }

            switch (sqlType)
            {
                case "tinyint":
                    if (lv < byte.MinValue || lv > byte.MaxValue)
                    {
                        message = $"Range: {byte.MinValue} to {byte.MaxValue}";
                        return false;
                    }
                    break;

                case "smallint":
                    if (lv < short.MinValue || lv > short.MaxValue)
                    {
                        message = $"Range: {short.MinValue} to {short.MaxValue}";
                        return false;
                    }
                    break;

                case "int":
                    if (lv < int.MinValue || lv > int.MaxValue)
                    {
                        message = $"Range: {int.MinValue} to {int.MaxValue}";
                        return false;
                    }
                    break;
            }

            return true;
        }

        public static bool TryValidateFloatingPoint(string raw, string sqlType, out string message)
        {
            message = string.Empty;

            if (raw.Equals("Infinity", StringComparison.OrdinalIgnoreCase) ||
                raw.Equals("+Infinity", StringComparison.OrdinalIgnoreCase) ||
                raw.Equals("-Infinity", StringComparison.OrdinalIgnoreCase) ||
                raw.Equals("NaN", StringComparison.OrdinalIgnoreCase))
            {
                message = "Invalid numeric value";
                return false;
            }

            if (sqlType == "real")
            {
                if (!float.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out float fv) ||
                    float.IsNaN(fv) || float.IsInfinity(fv))
                {
                    message = "Enter a valid floating-point number";
                    return false;
                }
                return true;
            }

            if (!double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out double dv) ||
                double.IsNaN(dv) || double.IsInfinity(dv))
            {
                message = "Enter a valid floating-point number";
                return false;
            }

            return true;
        }

        public static bool TryValidateDecimal(string raw, int? precision, int? scale, out string message)
        {
            message = string.Empty;

            if (raw.Equals("Infinity", StringComparison.OrdinalIgnoreCase) ||
                raw.Equals("+Infinity", StringComparison.OrdinalIgnoreCase) ||
                raw.Equals("-Infinity", StringComparison.OrdinalIgnoreCase) ||
                raw.Equals("NaN", StringComparison.OrdinalIgnoreCase))
            {
                message = "Invalid numeric value";
                return false;
            }

            if (!decimal.TryParse(raw, NumberStyles.Number, CultureInfo.InvariantCulture, out _))
            {
                message = "Enter a valid decimal";
                return false;
            }

            string normalized = raw.Trim();
            if (normalized.StartsWith("-", StringComparison.Ordinal))
                normalized = normalized.Substring(1);

            string[] parts = normalized.Split('.');
            int digitsBefore = parts[0].Replace(",", string.Empty).Length;
            int digitsAfter = parts.Length > 1 ? parts[1].Length : 0;
            int totalDigits = digitsBefore + digitsAfter;

            if (scale.HasValue && digitsAfter > scale.Value)
            {
                message = $"Only {scale.Value} digits allowed after decimal";
                return false;
            }

            if (precision.HasValue && totalDigits > precision.Value)
            {
                message = $"Maximum {precision.Value} digits allowed";
                return false;
            }

            if (precision.HasValue && scale.HasValue)
            {
                int maxIntegerDigits = precision.Value - scale.Value;
                if (digitsBefore > maxIntegerDigits)
                {
                    message = $"Maximum {maxIntegerDigits} digits allowed before decimal";
                    return false;
                }
            }

            return true;
        }

        public static bool ValidateValueForType(
            string raw,
            string? baseType,
            int? maxLen,
            int? precision,
            int? scale,
            out string message)
        {
            message = string.Empty;

            if (string.IsNullOrWhiteSpace(baseType) || string.IsNullOrWhiteSpace(raw))
                return true;

            string t = NormalizeType(baseType);

            if (IsIntegerType(t))
                return TryValidateInteger(raw, t, out message);

            if (IsFloatingPointType(t))
                return TryValidateFloatingPoint(raw, t, out message);

            if (IsDecimalType(t))
                return TryValidateDecimal(raw, precision, scale, out message);

            if (t == "bit")
            {
                if (!TryParseBit(raw, out _))
                {
                    message = "Enter true/false or 1/0";
                    return false;
                }
                return true;
            }

            if (IsDateType(t))
            {
                if (!DateTime.TryParse(raw, CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces, out _)
                    && !DateTime.TryParse(raw, CultureInfo.CurrentCulture, DateTimeStyles.AllowWhiteSpaces, out _))
                {
                    message = "Enter a valid date/time";
                    return false;
                }
                return true;
            }

            if (IsTextType(t) && maxLen.HasValue && raw.Length > maxLen.Value)
            {
                message = $"Maximum {maxLen.Value} characters allowed";
                return false;
            }

            return true;
        }

        public static List<string> SplitUnits(string? unitCsv)
        {
            return (unitCsv ?? string.Empty)
                .Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(x => x.Trim())
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        public static List<string> ResolveUnits(string? unitCsv, string? parameter)
        {
            List<string> units = SplitUnits(unitCsv);
            if (units.Count > 0)
                return units;

            if (!string.IsNullOrWhiteSpace(parameter))
            {
                try
                {
                    units = UnitConverisonEngine.GetUnitsFromParameter(parameter);
                }
                catch
                {
                    // Keep control creation resilient even if mapping is missing.
                }
            }

            return units;
        }

        public static string ResolveQuantityName(string column, string? parameter)
        {
            return !string.IsNullOrWhiteSpace(parameter)
                ? parameter.Trim()
                : (column ?? string.Empty).Trim();
        }

        public static object ConvertToSqlObject(string? raw, string? baseType, int? scale)
        {
            if (string.IsNullOrWhiteSpace(raw))
                return DBNull.Value;

            if (string.IsNullOrWhiteSpace(baseType))
                return raw;

            string t = NormalizeType(baseType);

            if (IsIntegerType(t))
            {
                if (!long.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out long lv))
                {
                    if (decimal.TryParse(raw, NumberStyles.Any, CultureInfo.InvariantCulture, out decimal decLv))
                        lv = Convert.ToInt64(Math.Round(decLv, 0, MidpointRounding.AwayFromZero));
                    else
                        return DBNull.Value;
                }

                return t switch
                {
                    "int" => lv >= int.MinValue && lv <= int.MaxValue ? (object)(int)lv : DBNull.Value,
                    "smallint" => lv >= short.MinValue && lv <= short.MaxValue ? (object)(short)lv : DBNull.Value,
                    "tinyint" => lv >= byte.MinValue && lv <= byte.MaxValue ? (object)(byte)lv : DBNull.Value,
                    _ => lv
                };
            }

            if (t == "decimal" || t == "numeric" || t == "money" || t == "smallmoney")
            {
                if (!decimal.TryParse(raw, NumberStyles.Any, CultureInfo.InvariantCulture, out decimal dv))
                    return DBNull.Value;

                if (scale.HasValue)
                    dv = Math.Round(dv, scale.Value, MidpointRounding.AwayFromZero);

                return dv;
            }

            if (t == "float")
            {
                if (!double.TryParse(raw, NumberStyles.Any, CultureInfo.InvariantCulture, out double d))
                    return DBNull.Value;

                if (scale.HasValue)
                    d = Math.Round(d, scale.Value, MidpointRounding.AwayFromZero);

                return d;
            }

            if (t == "real")
            {
                if (!float.TryParse(raw, NumberStyles.Any, CultureInfo.InvariantCulture, out float f))
                    return DBNull.Value;

                if (scale.HasValue)
                    f = (float)Math.Round(f, scale.Value, MidpointRounding.AwayFromZero);

                return f;
            }

            if (t == "bit")
                return TryParseBit(raw, out bool b) ? b : DBNull.Value;

            if (IsDateType(t))
            {
                if (DateTime.TryParse(raw, CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces, out DateTime dt) ||
                    DateTime.TryParse(raw, CultureInfo.CurrentCulture, DateTimeStyles.AllowWhiteSpaces, out dt))
                    return dt;

                return DBNull.Value;
            }

            if (t == "uniqueidentifier")
                return Guid.TryParse(raw, out Guid g) ? g : DBNull.Value;

            return raw;
        }
    }
}
