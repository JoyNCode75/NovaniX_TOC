using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
//using System.Buffers.Binary;

namespace NovaniX_TOC.Models
{
    public sealed class SieversM9Telemetry
    {
        public DateTime Timestamp { get; set; } = DateTime.Now;
        public bool IsConnected { get; set; }
        public bool HasNewData { get; set; }
        public bool HasError { get; set; }
        public bool IsStandby { get; set; }
        public bool Alarm1 { get; set; }
        public bool Alarm2 { get; set; }
        public bool Alarm3 { get; set; }
        public bool Alarm4 { get; set; }
        public ushort ErrorType { get; set; }
        public ushort ModeCode { get; set; }
        public string ModeName { get; set; } = "GRAB_MODE";
        public float TocValue { get; set; }
        public ushort TocStream { get; set; }
        public string TocUnit { get; set; } = "ppb";
        public float TcValue { get; set; }
        public ushort TcStream { get; set; }
        public string TcUnit { get; set; } = "ppb";
        public float IcValue { get; set; }
        public ushort IcStream { get; set; }
        public string IcUnit { get; set; } = "ppb";
    }

    public static class SieversM9Codec
    {
        public static float DecodeFloat(ushort highWord, ushort lowWord, bool wordSwapped)
        {
            ushort w0 = wordSwapped ? lowWord : highWord;
            ushort w1 = wordSwapped ? highWord : lowWord;

            byte[] bytes = new byte[4];
            bytes[0] = (byte)(w1 & 0xFF);
            bytes[1] = (byte)((w1 >> 8) & 0xFF);
            bytes[2] = (byte)(w0 & 0xFF);
            bytes[3] = (byte)((w0 >> 8) & 0xFF);

            if (!BitConverter.IsLittleEndian)
            {
                Array.Reverse(bytes);
            }

            float val = BitConverter.ToSingle(bytes, 0);
            return float.IsNaN(val) || float.IsInfinity(val) ? 0.0f : val;
        }

        public static string DecodeUnit(ushort unitCode)
        {
            switch (unitCode)
            {
                case 0:
                    return "ppb";
                case 1:
                    return "ppm";
                case 2:
                    return "mg/L";
                case 3:
                    return "ug/L";
                default:
                    return "ppb";
            }
        }

        public static string DecodeStream(ushort streamCode)
        {
            switch (streamCode)
            {
                case 0:
                    return "Vial / Grab Port";
                case 1:
                    return "Online Stream 1";
                case 2:
                    return "Online Stream 2";
                case 3:
                    return "Online Stream 3";
                default:
                    return $"Stream {streamCode}";
            }
        }

        public static string DecodeMode(ushort modeCode)
        {
            switch (modeCode)
            {
                case 0:
                    return "ONLINE_MODE";
                case 1:
                    return "GRAB_MODE";
                default:
                    return $"MODE_{modeCode}";
            }
        }
    }
}