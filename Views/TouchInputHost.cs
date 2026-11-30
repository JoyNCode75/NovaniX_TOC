using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace NovaniX_TOC.Views
{
    internal static class TouchInputHost
    {
        public static bool TryShowKeyboard(Window owner, string initialText, out string resultText)
        {
            resultText = initialText ?? string.Empty;

            // KeyboardControl이 UserControl인 경우 프레이리스 팝업 창으로 호스팅합니다.
            // 실제 KeyboardControl의 텍스트 속성명(예: InputText / Text)에 맞게 맞춰주세요.
            var keyboardControl = new KeyboardControl();
            SetStringPropertyIfExists(keyboardControl, initialText ?? string.Empty, "InputText", "Text", "InitialText");

            var host = new Window
            {
                Title = "Touch Keyboard",
                Owner = owner,
                WindowStyle = WindowStyle.None,
                ResizeMode = ResizeMode.NoResize,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                SizeToContent = SizeToContent.WidthAndHeight,
                Background = new SolidColorBrush(Color.FromRgb(0x1E, 0x22, 0x2B)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(0x00, 0xB4, 0xD8)),
                BorderThickness = new Thickness(1.5),
                Content = keyboardControl
            };

            // KeyboardControl 내부에 Close/Confirm/Cancel 이벤트나 버튼이 있는 경우
            // 확인 시 host.DialogResult = true; host.Close(); 가 호출되도록 연결합니다.
            bool? dialogResult = host.ShowDialog();
            if (dialogResult == true)
            {
                resultText = GetStringPropertyIfExists(keyboardControl, "ResultText", "InputText", "Text") ?? resultText;
                return true;
            }

            return false;
        }

        public static bool TryShowNumberPad(Window owner, string currentText, double min, double max, out string resultText)
        {
            resultText = currentText ?? "0";

            // NumberPadWindow 생성자/프로퍼티 시그니처에 맞춰 호출합니다.
            // 예: new NumberPadWindow(currentText, min, max) 또는 new NumberPadWindow()
            var pad = new NumberPadWindow
            {
                Owner = owner,
                WindowStartupLocation = WindowStartupLocation.CenterOwner
            };

            SetDoublePropertyIfExists(pad, min, "MinValue", "Minimum", "Min");
            SetDoublePropertyIfExists(pad, max, "MaxValue", "Maximum", "Max");
            SetStringPropertyIfExists(pad, currentText ?? "0", "InitialValueText", "ValueText", "Text");

            bool? dialogResult = pad.ShowDialog();
            if (dialogResult == true)
            {
                var numericObj = GetPropertyValueIfExists(pad, "ResultValue", "Value", "SelectedValue");
                if (numericObj is IConvertible convertible)
                {
                    double val = convertible.ToDouble(CultureInfo.InvariantCulture);
                    if (val < min) val = min;
                    if (val > max) val = max;
                    resultText = val.ToString("G6", CultureInfo.InvariantCulture);
                    return true;
                }

                var strResult = GetStringPropertyIfExists(pad, "ResultText", "Text");
                if (!string.IsNullOrWhiteSpace(strResult))
                {
                    resultText = strResult;
                    return true;
                }
            }

            return false;
        }

        private static void SetStringPropertyIfExists(object target, string value, params string[] names)
        {
            if (target == null) return;
            var type = target.GetType();
            foreach (var name in names)
            {
                var prop = type.GetProperty(name);
                if (prop != null && prop.CanWrite && prop.PropertyType == typeof(string))
                {
                    prop.SetValue(target, value);
                    return;
                }
            }
        }

        private static string GetStringPropertyIfExists(object target, params string[] names)
        {
            var val = GetPropertyValueIfExists(target, names);
            return val?.ToString();
        }

        private static void SetDoublePropertyIfExists(object target, double value, params string[] names)
        {
            if (target == null) return;
            var type = target.GetType();
            foreach (var name in names)
            {
                var prop = type.GetProperty(name);
                if (prop != null && prop.CanWrite)
                {
                    if (prop.PropertyType == typeof(double))
                    {
                        prop.SetValue(target, value);
                        return;
                    }
                    if (prop.PropertyType == typeof(decimal))
                    {
                        prop.SetValue(target, Convert.ToDecimal(value));
                        return;
                    }
                    if (prop.PropertyType == typeof(int))
                    {
                        prop.SetValue(target, Convert.ToInt32(Math.Round(value)));
                        return;
                    }
                }
            }
        }

        private static object GetPropertyValueIfExists(object target, params string[] names)
        {
            if (target == null) return null;
            var type = target.GetType();
            foreach (var name in names)
            {
                var prop = type.GetProperty(name);
                if (prop != null && prop.CanRead)
                {
                    return prop.GetValue(target);
                }
            }
            return null;
        }
    }
}