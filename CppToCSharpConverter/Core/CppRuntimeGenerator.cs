using System;
using System.Collections.Generic;
using System.Text;
using CppToCSharpConverter.Models;

namespace CppToCSharpConverter.Core
{
    public static class CppRuntimeGenerator
    {
        public static string GenerateRuntimeCode(string rootNamespace)
        {
            string ns = string.IsNullOrWhiteSpace(rootNamespace) ? "ConvertedCpp" : rootNamespace.Trim();
            var sb = new StringBuilder(12000);
            sb.AppendLine("// Auto-generated C++ Runtime Support Library for .NET Framework 4.8 (C# 7.3)");
            sb.AppendLine("// Provides managed pointer arithmetic (CppPointer<T>), C-string/CRT helpers, Win32/COM/ATL OLE DB shims.");
            sb.AppendLine();
            sb.AppendLine("using System;");
            sb.AppendLine("using System.Collections.Generic;");
            sb.AppendLine("using System.ComponentModel;");
            sb.AppendLine("using System.Data;");
            sb.AppendLine("using System.Data.OleDb;");
            sb.AppendLine("using System.Diagnostics;");
            sb.AppendLine("using System.Globalization;");
            sb.AppendLine("using System.IO;");
            sb.AppendLine("using System.Reflection;");
            sb.AppendLine("using System.Runtime.InteropServices;");
            sb.AppendLine("using System.Text;");
            sb.AppendLine("using System.Threading;");
            sb.AppendLine();
            sb.AppendLine("namespace " + ns);
            sb.AppendLine("{");
            sb.AppendLine("    public struct CppPointer<T>");
            sb.AppendLine("    {");
            sb.AppendLine("        public readonly T[] Buffer;");
            sb.AppendLine("        public readonly int Index;");
            sb.AppendLine();
            sb.AppendLine("        public CppPointer(T[] buffer, int index)");
            sb.AppendLine("        {");
            sb.AppendLine("            Buffer = buffer;");
            sb.AppendLine("            Index = index;");
            sb.AppendLine("        }");
            sb.AppendLine();
            sb.AppendLine("        public bool IsNull");
            sb.AppendLine("        {");
            sb.AppendLine("            get { return Buffer == null; }");
            sb.AppendLine("        }");
            sb.AppendLine();
            sb.AppendLine("        public T Value");
            sb.AppendLine("        {");
            sb.AppendLine("            get { return Buffer[Index]; }");
            sb.AppendLine("            set { Buffer[Index] = value; }");
            sb.AppendLine("        }");
            sb.AppendLine();
            sb.AppendLine("        public T this[int offset]");
            sb.AppendLine("        {");
            sb.AppendLine("            get { return Buffer[Index + offset]; }");
            sb.AppendLine("            set { Buffer[Index + offset] = value; }");
            sb.AppendLine("        }");
            sb.AppendLine();
            sb.AppendLine("        public static CppPointer<T> operator ++(CppPointer<T> p)");
            sb.AppendLine("        {");
            sb.AppendLine("            return new CppPointer<T>(p.Buffer, p.Index + 1);");
            sb.AppendLine("        }");
            sb.AppendLine();
            sb.AppendLine("        public static CppPointer<T> operator --(CppPointer<T> p)");
            sb.AppendLine("        {");
            sb.AppendLine("            return new CppPointer<T>(p.Buffer, p.Index - 1);");
            sb.AppendLine("        }");
            sb.AppendLine();
            sb.AppendLine("        public static CppPointer<T> operator +(CppPointer<T> p, int offset)");
            sb.AppendLine("        {");
            sb.AppendLine("            return new CppPointer<T>(p.Buffer, p.Index + offset);");
            sb.AppendLine("        }");
            sb.AppendLine();
            sb.AppendLine("        public static CppPointer<T> operator -(CppPointer<T> p, int offset)");
            sb.AppendLine("        {");
            sb.AppendLine("            return new CppPointer<T>(p.Buffer, p.Index - offset);");
            sb.AppendLine("        }");
            sb.AppendLine();
            sb.AppendLine("        public static int operator -(CppPointer<T> a, CppPointer<T> b)");
            sb.AppendLine("        {");
            sb.AppendLine("            return a.Index - b.Index;");
            sb.AppendLine("        }");
            sb.AppendLine();
            sb.AppendLine("        public static CppPointer<T> FromObject(object raw)");
            sb.AppendLine("        {");
            sb.AppendLine("            if (raw == null) return default(CppPointer<T>);");
            sb.AppendLine("            if (raw is CppPointer<T>) return (CppPointer<T>)raw;");
            sb.AppendLine("            T[] arr = raw as T[];");
            sb.AppendLine("            if (arr != null) return new CppPointer<T>(arr, 0);");
            sb.AppendLine("            if (raw is T) return new CppPointer<T>(new T[] { (T)raw }, 0);");
            sb.AppendLine("            throw new InvalidCastException(\"Cannot cast \" + raw.GetType().FullName + \" to CppPointer<\" + typeof(T).Name + \">\");");
            sb.AppendLine("        }");
            sb.AppendLine();
            sb.AppendLine("        public static implicit operator CppPointer<T>(T[] array)");
            sb.AppendLine("        {");
            sb.AppendLine("            return array == null ? default(CppPointer<T>) : new CppPointer<T>(array, 0);");
            sb.AppendLine("        }");
            sb.AppendLine();
            sb.AppendLine("        public static bool operator ==(CppPointer<T> a, CppPointer<T> b)");
            sb.AppendLine("        {");
            sb.AppendLine("            return ReferenceEquals(a.Buffer, b.Buffer) && a.Index == b.Index;");
            sb.AppendLine("        }");
            sb.AppendLine();
            sb.AppendLine("        public static bool operator !=(CppPointer<T> a, CppPointer<T> b)");
            sb.AppendLine("        {");
            sb.AppendLine("            return !(a == b);");
            sb.AppendLine("        }");
            sb.AppendLine();
            sb.AppendLine("        public static bool operator <(CppPointer<T> a, CppPointer<T> b) { return a.Index < b.Index; }");
            sb.AppendLine("        public static bool operator <=(CppPointer<T> a, CppPointer<T> b) { return a.Index <= b.Index; }");
            sb.AppendLine("        public static bool operator >(CppPointer<T> a, CppPointer<T> b) { return a.Index > b.Index; }");
            sb.AppendLine("        public static bool operator >=(CppPointer<T> a, CppPointer<T> b) { return a.Index >= b.Index; }");
            sb.AppendLine();
            sb.AppendLine("        public override bool Equals(object obj)");
            sb.AppendLine("        {");
            sb.AppendLine("            return (obj is CppPointer<T>) && (this == (CppPointer<T>)obj);");
            sb.AppendLine("        }");
            sb.AppendLine();
            sb.AppendLine("        public override int GetHashCode()");
            sb.AppendLine("        {");
            sb.AppendLine("            return ((Buffer != null ? Buffer.GetHashCode() : 0) * 397) ^ Index;");
            sb.AppendLine("        }");
            sb.AppendLine("    }");
            sb.AppendLine();
            sb.AppendLine("    public sealed class DbColumnMapping");
            sb.AppendLine("    {");
            sb.AppendLine("        public int Ordinal { get; private set; }");
            sb.AppendLine("        public string FieldName { get; private set; }");
            sb.AppendLine();
            sb.AppendLine("        public DbColumnMapping(int ordinal, string fieldName)");
            sb.AppendLine("        {");
            sb.AppendLine("            Ordinal = ordinal;");
            sb.AppendLine("            FieldName = fieldName;");
            sb.AppendLine("        }");
            sb.AppendLine("    }");
            sb.AppendLine();
            sb.AppendLine("    public class CppPair<T1, T2>");
            sb.AppendLine("    {");
            sb.AppendLine("        public T1 first;");
            sb.AppendLine("        public T2 second;");
            sb.AppendLine();
            sb.AppendLine("        public T1 Item1 { get { return first; } set { first = value; } }");
            sb.AppendLine("        public T2 Item2 { get { return second; } set { second = value; } }");
            sb.AppendLine();
            sb.AppendLine("        public CppPair() { }");
            sb.AppendLine("        public CppPair(T1 firstVal, T2 secondVal) { first = firstVal; second = secondVal; }");
            sb.AppendLine("    }");
            sb.AppendLine();
            sb.AppendLine("    public sealed class CppFileStream : IDisposable");
            sb.AppendLine("    {");
            sb.AppendLine("        public StreamReader Reader { get; private set; }");
            sb.AppendLine("        public StreamWriter Writer { get; private set; }");
            sb.AppendLine();
            sb.AppendLine("        public static CppFileStream FOpen(string path, string mode)");
            sb.AppendLine("        {");
            sb.AppendLine("            var fs = new CppFileStream();");
            sb.AppendLine("            if (mode != null && mode.IndexOf('r') >= 0)");
            sb.AppendLine("                fs.Reader = new StreamReader(path);");
            sb.AppendLine("            else");
            sb.AppendLine("                fs.Writer = new StreamWriter(path, mode != null && mode.IndexOf('a') >= 0);");
            sb.AppendLine("            return fs;");
            sb.AppendLine("        }");
            sb.AppendLine();
            sb.AppendLine("        public void Dispose()");
            sb.AppendLine("        {");
            sb.AppendLine("            if (Reader != null) { Reader.Dispose(); Reader = null; }");
            sb.AppendLine("            if (Writer != null) { Writer.Dispose(); Writer = null; }");
            sb.AppendLine("        }");
            sb.AppendLine("    }");
            sb.AppendLine();
            sb.AppendLine("    public static class CppRuntime");
            sb.AppendLine("    {");
            sb.AppendLine("        public const int COINIT_MULTITHREADED = 0x0;");
            sb.AppendLine("        public const int MB_OK = 0x0;");
            sb.AppendLine("        public const int S_OK = 0x0;");
            sb.AppendLine("        public const int DB_S_ENDOFROWSET = 0x00040EC6;");
            sb.AppendLine("        public const int DBROWSTATUS_S_OK = 0;");
            sb.AppendLine("        public const int DBPROPSET_ROWSET = 1;");
            sb.AppendLine("        public const int DBPROP_CANFETCHBACKWARDS = 1;");
            sb.AppendLine("        public const int DBPROP_IRowsetScroll = 2;");
            sb.AppendLine("        public const int DBPROP_IRowsetChange = 3;");
            sb.AppendLine("        public const int DBPROP_UPDATABILITY = 4;");
            sb.AppendLine("        public const int DBPROPVAL_UP_CHANGE = 1;");
            sb.AppendLine("        public const int DBPROPVAL_UP_INSERT = 2;");
            sb.AppendLine("        public const int DBPROPVAL_UP_DELETE = 4;");
            sb.AppendLine("        public const int STD_OUTPUT_HANDLE = -11;");
            sb.AppendLine("        public const uint WAIT_OBJECT_0 = 0;");
            sb.AppendLine("        public const uint WAIT_TIMEOUT = 0x00000102u;");
            sb.AppendLine("        public const uint INFINITE = 0xFFFFFFFFu;");
            sb.AppendLine("        public const uint NO_ERROR = 0;");
            sb.AppendLine("        public const uint ERROR_MORE_DATA = 234;");
            sb.AppendLine("        public const uint ERROR_BAD_DEVICE = 1200;");
            sb.AppendLine("        public const uint ERROR_NOT_CONNECTED = 2250;");
            sb.AppendLine("        public const uint ERROR_CONNECTION_UNAVAIL = 1201;");
            sb.AppendLine("        public const uint STARTF_USESHOWWINDOW = 0x00000001u;");
            sb.AppendLine("        public const int SW_HIDE = 0;");
            sb.AppendLine("        public const int SW_NORMAL = 1;");
            sb.AppendLine("        public const uint CREATE_NEW_PROCESS_GROUP = 0x00000200u;");
            sb.AppendLine("        public const uint FORMAT_MESSAGE_ALLOCATE_BUFFER = 0x00000100u;");
            sb.AppendLine("        public const uint FORMAT_MESSAGE_FROM_SYSTEM = 0x00001000u;");
            sb.AppendLine("        public const uint FORMAT_MESSAGE_IGNORE_INSERTS = 0x00000200u;");
            sb.AppendLine("        public const int LANG_NEUTRAL = 0x00;");
            sb.AppendLine("        public const int SUBLANG_DEFAULT = 0x01;");
            sb.AppendLine("        public const int E2BIG = 7;");
            sb.AppendLine("        public const int ENOENT = 2;");
            sb.AppendLine("        public const int ENOEXEC = 8;");
            sb.AppendLine("        public const int ENOMEM = 12;");
            sb.AppendLine();
            sb.AppendLine("        public static T[] NewArray<T>(int count) where T : new()");
            sb.AppendLine("        {");
            sb.AppendLine("            if (count < 0) throw new ArgumentOutOfRangeException(\"count\");");
            sb.AppendLine("            T[] arr = new T[count];");
            sb.AppendLine("            for (int i = 0; i < count; i++)");
            sb.AppendLine("                arr[i] = new T();");
            sb.AppendLine("            return arr;");
            sb.AppendLine("        }");
            sb.AppendLine();
            sb.AppendLine("        public static char CharAt(string s, int index)");
            sb.AppendLine("        {");
            sb.AppendLine("            if (string.IsNullOrEmpty(s) || index < 0 || index >= s.Length) return '\\0';");
            sb.AppendLine("            return s[index];");
            sb.AppendLine("        }");
            sb.AppendLine();
            sb.AppendLine("        public static string SetCharAt(string s, int index, char value)");
            sb.AppendLine("        {");
            sb.AppendLine("            if (index < 0) return s ?? string.Empty;");
            sb.AppendLine("            if (value == '\\0') return TruncateAt(s, index);");
            sb.AppendLine("            string src = s ?? string.Empty;");
            sb.AppendLine("            if (index >= src.Length) src = src.PadRight(index + 1, ' ');");
            sb.AppendLine("            char[] chars = src.ToCharArray();");
            sb.AppendLine("            chars[index] = value;");
            sb.AppendLine("            return new string(chars);");
            sb.AppendLine("        }");
            sb.AppendLine();
            sb.AppendLine("        public static string TruncateAt(string s, int maxLen)");
            sb.AppendLine("        {");
            sb.AppendLine("            if (string.IsNullOrEmpty(s) || maxLen <= 0) return string.Empty;");
            sb.AppendLine("            return s.Length > maxLen ? s.Substring(0, maxLen) : s;");
            sb.AppendLine("        }");
            sb.AppendLine("        public static string TruncateAt(string s, uint maxLen) { return TruncateAt(s, (int)maxLen); }");
            sb.AppendLine("        public static string SetCharAt(string s, uint index, char value) { return SetCharAt(s, (int)index, value); }");
            sb.AppendLine();
            sb.AppendLine("        public static string MemSetString(int value, int count)");
            sb.AppendLine("        {");
            sb.AppendLine("            if (value == 0 || count <= 0) return string.Empty;");
            sb.AppendLine("            return new string((char)value, count);");
            sb.AppendLine("        }");
            sb.AppendLine();
            sb.AppendLine("        public static string StrNCpy(string source, int maxChars)");
            sb.AppendLine("        {");
            sb.AppendLine("            if (string.IsNullOrEmpty(source) || maxChars <= 0) return string.Empty;");
            sb.AppendLine("            int nullIdx = source.IndexOf('\\0');");
            sb.AppendLine("            string clean = nullIdx >= 0 ? source.Substring(0, nullIdx) : source;");
            sb.AppendLine("            int maxContent = Math.Max(0, maxChars - 1);");
            sb.AppendLine("            return clean.Length > maxContent ? clean.Substring(0, maxContent) : clean;");
            sb.AppendLine("        }");
            sb.AppendLine();
            sb.AppendLine("        public static string StrCpy(string source)");
            sb.AppendLine("        {");
            sb.AppendLine("            if (string.IsNullOrEmpty(source)) return string.Empty;");
            sb.AppendLine("            int nullIdx = source.IndexOf('\\0');");
            sb.AppendLine("            return nullIdx >= 0 ? source.Substring(0, nullIdx) : source;");
            sb.AppendLine("        }");
            sb.AppendLine();
            sb.AppendLine("        public static string StrCat(string dest, string src)");
            sb.AppendLine("        {");
            sb.AppendLine("            return (dest ?? string.Empty) + (src ?? string.Empty);");
            sb.AppendLine("        }");
            sb.AppendLine();
            sb.AppendLine("        public static int StrLen(string s)");
            sb.AppendLine("        {");
            sb.AppendLine("            return string.IsNullOrEmpty(s) ? 0 : s.Length;");
            sb.AppendLine("        }");
            sb.AppendLine();
            sb.AppendLine("        public static int StrCmp(string a, string b)");
            sb.AppendLine("        {");
            sb.AppendLine("            return string.CompareOrdinal(a ?? string.Empty, b ?? string.Empty);");
            sb.AppendLine("        }");
            sb.AppendLine();
            sb.AppendLine("        public static int StrNCmp(string a, string b, int count)");
            sb.AppendLine("        {");
            sb.AppendLine("            string sa = a ?? string.Empty;");
            sb.AppendLine("            string sb = b ?? string.Empty;");
            sb.AppendLine("            if (sa.Length > count) sa = sa.Substring(0, count);");
            sb.AppendLine("            if (sb.Length > count) sb = sb.Substring(0, count);");
            sb.AppendLine("            return string.CompareOrdinal(sa, sb);");
            sb.AppendLine("        }");
            sb.AppendLine();
            sb.AppendLine("        public static int StrICmp(string a, string b)");
            sb.AppendLine("        {");
            sb.AppendLine("            return string.Compare(a ?? string.Empty, b ?? string.Empty, StringComparison.OrdinalIgnoreCase);");
            sb.AppendLine("        }");
            sb.AppendLine();
            sb.AppendLine("        public static int AToI(string s)");
            sb.AppendLine("        {");
            sb.AppendLine("            int val;");
            sb.AppendLine("            return int.TryParse((s ?? string.Empty).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out val) ? val : 0;");
            sb.AppendLine("        }");
            sb.AppendLine();
            sb.AppendLine("        public static long AToL(string s)");
            sb.AppendLine("        {");
            sb.AppendLine("            long val;");
            sb.AppendLine("            return long.TryParse((s ?? string.Empty).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out val) ? val : 0L;");
            sb.AppendLine("        }");
            sb.AppendLine();
            sb.AppendLine("        public static double AToF(string s)");
            sb.AppendLine("        {");
            sb.AppendLine("            double val;");
            sb.AppendLine("            return double.TryParse((s ?? string.Empty).Trim(), NumberStyles.Float | NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out val) ? val : 0.0;");
            sb.AppendLine("        }");
            sb.AppendLine();
            sb.AppendLine("        public static double FMod(double x, double y)");
            sb.AppendLine("        {");
            sb.AppendLine("            return x % y;");
            sb.AppendLine("        }");
            sb.AppendLine();
            sb.AppendLine("        public static string SPrintf(string format, params object[] args)");
            sb.AppendLine("        {");
            sb.AppendLine("            if (string.IsNullOrEmpty(format)) return string.Empty;");
            sb.AppendLine("            int nullIdx = format.IndexOf('\\0');");
            sb.AppendLine("            string cleanFmt = nullIdx >= 0 ? format.Substring(0, nullIdx) : format;");
            sb.AppendLine("            if (args == null || args.Length == 0) return cleanFmt;");
            sb.AppendLine("            var sb = new StringBuilder();");
            sb.AppendLine("            int argIdx = 0;");
            sb.AppendLine("            for (int i = 0; i < cleanFmt.Length; i++)");
            sb.AppendLine("            {");
            sb.AppendLine("                if (cleanFmt[i] == '%' && i + 1 < cleanFmt.Length)");
            sb.AppendLine("                {");
            sb.AppendLine("                    if (cleanFmt[i + 1] == '%') { sb.Append('%'); i++; continue; }");
            sb.AppendLine("                    int j = i + 1;");
            sb.AppendLine("                    while (j < cleanFmt.Length && \"-+ #0\".IndexOf(cleanFmt[j]) >= 0) j++;");
            sb.AppendLine("                    string flags = cleanFmt.Substring(i + 1, j - (i + 1));");
            sb.AppendLine("                    int widthStart = j;");
            sb.AppendLine("                    while (j < cleanFmt.Length && char.IsDigit(cleanFmt[j])) j++;");
            sb.AppendLine("                    int width = 0;");
            sb.AppendLine("                    if (j > widthStart) int.TryParse(cleanFmt.Substring(widthStart, j - widthStart), out width);");
            sb.AppendLine("                    int precision = -1;");
            sb.AppendLine("                    if (j < cleanFmt.Length && cleanFmt[j] == '.')");
            sb.AppendLine("                    {");
            sb.AppendLine("                        j++;");
            sb.AppendLine("                        int precStart = j;");
            sb.AppendLine("                        while (j < cleanFmt.Length && char.IsDigit(cleanFmt[j])) j++;");
            sb.AppendLine("                        if (j > precStart) int.TryParse(cleanFmt.Substring(precStart, j - precStart), out precision);");
            sb.AppendLine("                        else precision = 0;");
            sb.AppendLine("                    }");
            sb.AppendLine("                    while (j < cleanFmt.Length && \"lhLzjt\".IndexOf(cleanFmt[j]) >= 0) j++;");
            sb.AppendLine("                    if (j < cleanFmt.Length && argIdx < args.Length)");
            sb.AppendLine("                    {");
            sb.AppendLine("                        char spec = cleanFmt[j];");
            sb.AppendLine("                        object val = args[argIdx++];");
            sb.AppendLine("                        string formatted = FormatPrintArg(spec, flags, width, precision, val);");
            sb.AppendLine("                        sb.Append(formatted);");
            sb.AppendLine("                        i = j;");
            sb.AppendLine("                        continue;");
            sb.AppendLine("                    }");
            sb.AppendLine("                }");
            sb.AppendLine("                sb.Append(cleanFmt[i]);");
            sb.AppendLine("            }");
            sb.AppendLine("            return sb.ToString();");
            sb.AppendLine("        }");
            sb.AppendLine();
            sb.AppendLine("        private static string FormatPrintArg(char spec, string flags, int width, int precision, object val)");
            sb.AppendLine("        {");
            sb.AppendLine("            bool leftAlign = flags.IndexOf('-') >= 0;");
            sb.AppendLine("            bool zeroPad = !leftAlign && flags.IndexOf('0') >= 0;");
            sb.AppendLine("            string text;");
            sb.AppendLine("            try");
            sb.AppendLine("            {");
            sb.AppendLine("                switch (spec)");
            sb.AppendLine("                {");
            sb.AppendLine("                    case 'd':");
            sb.AppendLine("                    case 'i':");
            sb.AppendLine("                        long iv = Convert.ToInt64(val, CultureInfo.InvariantCulture);");
            sb.AppendLine("                        text = precision >= 0 ? iv.ToString(\"D\" + precision, CultureInfo.InvariantCulture) : iv.ToString(CultureInfo.InvariantCulture);");
            sb.AppendLine("                        break;");
            sb.AppendLine("                    case 'u':");
            sb.AppendLine("                        ulong uv = Convert.ToUInt64(val, CultureInfo.InvariantCulture);");
            sb.AppendLine("                        text = precision >= 0 ? uv.ToString(\"D\" + precision, CultureInfo.InvariantCulture) : uv.ToString(CultureInfo.InvariantCulture);");
            sb.AppendLine("                        break;");
            sb.AppendLine("                    case 'x':");
            sb.AppendLine("                        text = Convert.ToInt64(val, CultureInfo.InvariantCulture).ToString(precision >= 0 ? \"x\" + precision : \"x\", CultureInfo.InvariantCulture);");
            sb.AppendLine("                        break;");
            sb.AppendLine("                    case 'X':");
            sb.AppendLine("                        text = Convert.ToInt64(val, CultureInfo.InvariantCulture).ToString(precision >= 0 ? \"X\" + precision : \"X\", CultureInfo.InvariantCulture);");
            sb.AppendLine("                        break;");
            sb.AppendLine("                    case 'o':");
            sb.AppendLine("                        text = Convert.ToString(Convert.ToInt64(val, CultureInfo.InvariantCulture), 8);");
            sb.AppendLine("                        break;");
            sb.AppendLine("                    case 'f':");
            sb.AppendLine("                    case 'F':");
            sb.AppendLine("                        double dv = Convert.ToDouble(val, CultureInfo.InvariantCulture);");
            sb.AppendLine("                        text = dv.ToString(\"F\" + (precision >= 0 ? precision : 6), CultureInfo.InvariantCulture);");
            sb.AppendLine("                        break;");
            sb.AppendLine("                    case 'e':");
            sb.AppendLine("                    case 'E':");
            sb.AppendLine("                        text = Convert.ToDouble(val, CultureInfo.InvariantCulture).ToString(spec.ToString() + (precision >= 0 ? precision.ToString() : \"6\"), CultureInfo.InvariantCulture);");
            sb.AppendLine("                        break;");
            sb.AppendLine("                    case 'g':");
            sb.AppendLine("                    case 'G':");
            sb.AppendLine("                        text = Convert.ToDouble(val, CultureInfo.InvariantCulture).ToString(spec.ToString() + (precision >= 0 ? precision.ToString() : \"\"), CultureInfo.InvariantCulture);");
            sb.AppendLine("                        break;");
            sb.AppendLine("                    case 'c':");
            sb.AppendLine("                        text = (val is char) ? val.ToString() : ((char)Convert.ToInt32(val, CultureInfo.InvariantCulture)).ToString();");
            sb.AppendLine("                        break;");
            sb.AppendLine("                    case 's':");
            sb.AppendLine("                        text = Convert.ToString(val, CultureInfo.InvariantCulture) ?? string.Empty;");
            sb.AppendLine("                        if (precision >= 0 && text.Length > precision) text = text.Substring(0, precision);");
            sb.AppendLine("                        break;");
            sb.AppendLine("                    default:");
            sb.AppendLine("                        text = Convert.ToString(val, CultureInfo.InvariantCulture) ?? string.Empty;");
            sb.AppendLine("                        break;");
            sb.AppendLine("                }");
            sb.AppendLine("            }");
            sb.AppendLine("            catch");
            sb.AppendLine("            {");
            sb.AppendLine("                text = Convert.ToString(val, CultureInfo.InvariantCulture) ?? string.Empty;");
            sb.AppendLine("            }");
            sb.AppendLine("            if (width > text.Length)");
            sb.AppendLine("            {");
            sb.AppendLine("                if (leftAlign) return text.PadRight(width, ' ');");
            sb.AppendLine("                if (zeroPad && text.Length > 0 && text[0] == '-') return \"-\" + text.Substring(1).PadLeft(width - 1, '0');");
            sb.AppendLine("                return text.PadLeft(width, zeroPad ? '0' : ' ');");
            sb.AppendLine("            }");
            sb.AppendLine("            return text;");
            sb.AppendLine("        }");
            sb.AppendLine();
            sb.AppendLine("        public static void MemSet<T>(T[] buffer, T value, int count)");
            sb.AppendLine("        {");
            sb.AppendLine("            if (buffer == null) return;");
            sb.AppendLine("            int limit = Math.Min(buffer.Length, count);");
            sb.AppendLine("            for (int i = 0; i < limit; i++) buffer[i] = value;");
            sb.AppendLine("        }");
            sb.AppendLine();
            sb.AppendLine("        public static void MemCpy<T>(T[] dest, T[] src, int count)");
            sb.AppendLine("        {");
            sb.AppendLine("            if (dest == null || src == null) return;");
            sb.AppendLine("            int limit = Math.Min(Math.Min(dest.Length, src.Length), count);");
            sb.AppendLine("            Array.Copy(src, 0, dest, 0, limit);");
            sb.AppendLine("        }");
            sb.AppendLine();
            sb.AppendLine("        public static int SizeOf<T>()");
            sb.AppendLine("        {");
            sb.AppendLine("            Type t = typeof(T);");
            sb.AppendLine("            if (t == typeof(bool)) return 1;");
            sb.AppendLine("            if (t == typeof(char)) return 2;");
            sb.AppendLine("            if (t.IsEnum) t = Enum.GetUnderlyingType(t);");
            sb.AppendLine("            if (t.IsValueType)");
            sb.AppendLine("            {");
            sb.AppendLine("                try { return Marshal.SizeOf(t); } catch { return IntPtr.Size; }");
            sb.AppendLine("            }");
            sb.AppendLine("            return IntPtr.Size;");
            sb.AppendLine("        }");
            sb.AppendLine();
            sb.AppendLine("        public static int SizeOf<T>(T value)");
            sb.AppendLine("        {");
            sb.AppendLine("            string s = value as string;");
            sb.AppendLine("            if (s != null) return s.Length + 1;");
            sb.AppendLine("            return SizeOf<T>();");
            sb.AppendLine("        }");
            sb.AppendLine();
            sb.AppendLine("        public static void DisposeIfNeeded<T>(ref T instance) where T : class");
            sb.AppendLine("        {");
            sb.AppendLine("            IDisposable disp = instance as IDisposable;");
            sb.AppendLine("            if (disp != null) disp.Dispose();");
            sb.AppendLine("            instance = null;");
            sb.AppendLine("        }");
            sb.AppendLine();
            sb.AppendLine("        // Win32 / COM / CRT compatibility methods");
            sb.AppendLine("        public static bool Failed(int hr) { return hr < 0; }");
            sb.AppendLine("        public static bool Succeeded(int hr) { return hr >= 0; }");
            sb.AppendLine("        public static int CoInitializeEx(object reserved, int coInit) { return 0; }");
            sb.AppendLine("        public static void CoUninitialize() { }");
            sb.AppendLine("        public static void SysFreeString(string bstr) { }");
            sb.AppendLine("        public static uint GetUserDefaultLCID() { return (uint)CultureInfo.CurrentCulture.LCID; }");
            sb.AppendLine("        public static int GetErrorInfo(uint reserved, out IErrorInfo errInfo) { errInfo = null; return 1; }");
            sb.AppendLine("        public static int MessageBox(object hwnd, string text, string caption, int type) { Debug.WriteLine(caption + \": \" + text); return 1; }");
            sb.AppendLine("        public static bool CopyFile(string src, string dst, bool failIfExists) { try { File.Copy(src, dst, !failIfExists); return true; } catch { return false; } }");
            sb.AppendLine("        public static bool DeleteFile(string path) { try { if (File.Exists(path)) File.Delete(path); return true; } catch { return false; } }");
            sb.AppendLine("        public static int RenameFile(string oldPath, string newPath) { try { File.Move(oldPath, newPath); return 0; } catch { return -1; } }");
            sb.AppendLine("        public static int GetModuleFileName(object hModule, string buffer, int size) { string loc = Assembly.GetExecutingAssembly().Location ?? string.Empty; return loc.Length; }");
            sb.AppendLine("        public static int GetModuleFileName(object hModule, ref string buffer, int size) { buffer = Assembly.GetExecutingAssembly().Location ?? string.Empty; return buffer.Length; }");
            sb.AppendLine("        public static uint GetModuleFileName(object hModule, string buffer, uint size) { string loc = Assembly.GetExecutingAssembly().Location ?? string.Empty; return (uint)loc.Length; }");
            sb.AppendLine("        public static int FOpenS(out CppFileStream stream, string path, string mode) { try { stream = CppFileStream.FOpen(path, mode); return 0; } catch { stream = null; return -1; } }");
            sb.AppendLine("        public static int FClose(CppFileStream stream) { if (stream != null) stream.Dispose(); return 0; }");
            sb.AppendLine("        public static int PrintF(string fmt, params object[] args) { Console.Write(SPrintf(fmt, args)); return 0; }");
            sb.AppendLine("        public static int FPrintF(CppFileStream stream, string fmt, params object[] args) { if (stream != null && stream.Writer != null) stream.Writer.Write(SPrintf(fmt, args)); return 0; }");
            sb.Append(@"        public static int SScanF(string input, string format, params object[] args) { return 0; }
        public static CppPair<T1, T2> MakePair<T1, T2>(T1 first, T2 second) { return new CppPair<T1, T2>(first, second); }
        public static CppPointer<char> ToCharPointer(string s) { return new CppPointer<char>(((s ?? string.Empty) + ""\0"").ToCharArray(), 0); }
        public static string FromCharPointer(CppPointer<char> p)
        {
            if (p.IsNull) return string.Empty;
            int len = 0;
            while (p.Index + len < p.Buffer.Length && p.Buffer[p.Index + len] != '\0') len++;
            return len > 0 ? new string(p.Buffer, p.Index, len) : string.Empty;
        }
        public static string AllocCharString(object size) { return string.Empty; }
        public static bool GetEnvironmentVariable(out string target, string name)
        {
            target = Environment.GetEnvironmentVariable(name ?? string.Empty) ?? string.Empty;
            return target.Length > 0;
        }
        public static bool SetEnvironmentVariable(string name, string value)
        {
            try { Environment.SetEnvironmentVariable(name, value); return true; } catch { return false; }
        }
        public static int PutEnv(string expr)
        {
            if (string.IsNullOrEmpty(expr)) return -1;
            int eq = expr.IndexOf('=');
            if (eq <= 0) return -1;
            try { Environment.SetEnvironmentVariable(expr.Substring(0, eq), expr.Substring(eq + 1)); return 0; } catch { return -1; }
        }
        public static int GetPid() { return Process.GetCurrentProcess().Id; }
        public static int ChDir(string path)
        {
            try { Directory.SetCurrentDirectory(path ?? string.Empty); return 0; } catch { return -1; }
        }
        public static int System(string command)
        {
            if (string.IsNullOrWhiteSpace(command)) return 0;
            try
            {
                var psi = new ProcessStartInfo(""cmd.exe"", ""/c "" + command);
                psi.UseShellExecute = false;
                using (Process p = Process.Start(psi))
                {
                    if (p == null) return -1;
                    p.WaitForExit();
                    return p.ExitCode;
                }
            }
            catch { return -1; }
        }
        public static void Sleep(uint milliseconds) { Thread.Sleep((int)milliseconds); }
        public static bool IsDigit(char c) { return char.IsDigit(c); }
        public static bool IsDigit(int c) { return c >= '0' && c <= '9'; }
        public static string SetW(int width) { return string.Empty; }
        public static bool PathIsDirectory(string path) { return !string.IsNullOrEmpty(path) && Directory.Exists(path); }
        public static bool CreateDirectory(string path, object securityAttributes)
        {
            try { Directory.CreateDirectory(path); return true; } catch { return false; }
        }

        private static readonly object _handleLock = new object();
        private static int _nextHandleId = 100;
        private static readonly Dictionary<IntPtr, EventWaitHandle> _eventHandles = new Dictionary<IntPtr, EventWaitHandle>();
        private static readonly Dictionary<IntPtr, Process> _procHandles = new Dictionary<IntPtr, Process>();
        [ThreadStatic]
        private static uint _lastError;

        public static uint GetLastError() { return _lastError != 0 ? _lastError : (uint)Marshal.GetLastWin32Error(); }
        public static uint MakeLangId(int primary, int sub) { return (uint)(((sub & 0x3FF) << 10) | (primary & 0x3FF)); }
        public static uint FormatMessage(uint flags, object src, uint msgId, uint langId, out object buffer, uint size, object args)
        {
            string msg = new Win32Exception((int)msgId).Message ?? string.Empty;
            buffer = msg;
            return (uint)msg.Length;
        }
        public static object LocalFree(object mem) { return null; }
        public static IntPtr GetStdHandle(int nStdHandle) { return new IntPtr(nStdHandle); }
        public static bool SetConsoleScreenBufferSize(IntPtr hConsoleOutput, COORD size)
        {
            try
            {
                if (size.X > 0 && size.Y > 0) Console.SetBufferSize(Math.Max((int)size.X, Console.WindowWidth), Math.Max((int)size.Y, Console.WindowHeight));
                return true;
            }
            catch { return false; }
        }
        public static bool SetConsoleTitle(string title) { try { Console.Title = title ?? string.Empty; return true; } catch { return false; } }
        public static bool SetConsoleCtrlHandler(Func<uint, bool> handler, bool add)
        {
            if (handler != null && add)
                Console.CancelKeyPress += (s, e) => { e.Cancel = !handler(0); };
            return true;
        }
        public static bool ReadConsoleOutputCharacter(IntPtr hConsoleOutput, ref string buffer, int length, COORD coord, out uint charsRead)
        {
            charsRead = 0;
            buffer = string.Empty;
            return false;
        }
        public static bool FreeConsole() { return true; }
        public static uint WNetGetConnection(string localName, ref string remoteName, CppPointer<uint> length)
        {
            remoteName = string.Empty;
            return ERROR_NOT_CONNECTED;
        }
        public static IntPtr CreateEvent(object attrs, bool manualReset, bool initialState, string name)
        {
            try
            {
                var ev = new EventWaitHandle(initialState, manualReset ? EventResetMode.ManualReset : EventResetMode.AutoReset, string.IsNullOrEmpty(name) ? null : name);
                lock (_handleLock)
                {
                    IntPtr h = new IntPtr(_nextHandleId++);
                    _eventHandles[h] = ev;
                    return h;
                }
            }
            catch { return IntPtr.Zero; }
        }
        public static bool SetEvent(IntPtr hEvent)
        {
            EventWaitHandle ev;
            lock (_handleLock) { _eventHandles.TryGetValue(hEvent, out ev); }
            if (ev == null) return false;
            return ev.Set();
        }
        public static uint WaitForSingleObject(IntPtr hHandle, uint milliseconds)
        {
            int ms = (milliseconds == INFINITE) ? Timeout.Infinite : (int)milliseconds;
            Process p;
            EventWaitHandle ev;
            lock (_handleLock)
            {
                _procHandles.TryGetValue(hHandle, out p);
                _eventHandles.TryGetValue(hHandle, out ev);
            }
            if (p != null) return p.WaitForExit(ms) ? WAIT_OBJECT_0 : WAIT_TIMEOUT;
            if (ev != null) return ev.WaitOne(ms) ? WAIT_OBJECT_0 : WAIT_TIMEOUT;
            return WAIT_OBJECT_0;
        }
        public static uint WaitForMultipleObjects(int count, IntPtr[] handles, bool waitAll, uint milliseconds)
        {
            if (handles == null || count <= 0) return WAIT_TIMEOUT;
            var waitList = new List<WaitHandle>();
            lock (_handleLock)
            {
                for (int i = 0; i < count && i < handles.Length; i++)
                {
                    EventWaitHandle ev;
                    if (_eventHandles.TryGetValue(handles[i], out ev) && ev != null)
                        waitList.Add(ev);
                }
            }
            if (waitList.Count == 0) return WAIT_OBJECT_0;
            int ms = (milliseconds == INFINITE) ? Timeout.Infinite : (int)milliseconds;
            if (waitAll) return WaitHandle.WaitAll(waitList.ToArray(), ms) ? WAIT_OBJECT_0 : WAIT_TIMEOUT;
            int idx = WaitHandle.WaitAny(waitList.ToArray(), ms);
            return idx == WaitHandle.WaitTimeout ? WAIT_TIMEOUT : (WAIT_OBJECT_0 + (uint)idx);
        }
        public static int CreateProcess(string appName, string cmdLine, object procAttrs, object threadAttrs, bool inheritHandles, uint creationFlags, object env, string curDir, STARTUPINFO si, PROCESS_INFORMATION pi)
        {
            try
            {
                string raw = (cmdLine ?? appName ?? string.Empty).Trim();
                string exe = raw;
                string args = string.Empty;
                if (raw.Length > 0 && raw[0] == (char)34)
                {
                    int endQ = raw.IndexOf((char)34, 1);
                    if (endQ > 1) { exe = raw.Substring(1, endQ - 1); args = raw.Substring(endQ + 1).Trim(); }
                }
                else
                {
                    int sp = raw.IndexOf(' ');
                    if (sp > 0) { exe = raw.Substring(0, sp); args = raw.Substring(sp + 1).Trim(); }
                }
                var psi = new ProcessStartInfo(exe, args);
                psi.UseShellExecute = false;
                if (!string.IsNullOrEmpty(curDir)) psi.WorkingDirectory = curDir;
                if (si != null && (si.dwFlags & STARTF_USESHOWWINDOW) != 0 && si.wShowWindow == SW_HIDE)
                    psi.CreateNoWindow = true;
                Process p = Process.Start(psi);
                if (p == null) { _lastError = 2; return 0; }
                lock (_handleLock)
                {
                    IntPtr h = new IntPtr(_nextHandleId++);
                    _procHandles[h] = p;
                    if (pi != null) { pi.hProcess = h; pi.hThread = IntPtr.Zero; pi.dwProcessId = (uint)p.Id; }
                }
                _lastError = 0;
                return 1;
            }
            catch (Win32Exception wex) { _lastError = (uint)wex.NativeErrorCode; return 0; }
            catch { _lastError = 1; return 0; }
        }
        public static bool TerminateProcess(IntPtr hProcess, uint exitCode)
        {
            Process p;
            lock (_handleLock) { _procHandles.TryGetValue(hProcess, out p); }
            if (p == null) return false;
            try { if (!p.HasExited) p.Kill(); return true; } catch { return false; }
        }
        public static bool CloseHandle(IntPtr hObject)
        {
            if (hObject == IntPtr.Zero) return true;
            lock (_handleLock)
            {
                EventWaitHandle ev;
                if (_eventHandles.TryGetValue(hObject, out ev)) { try { ev.Dispose(); } catch { } _eventHandles.Remove(hObject); return true; }
                Process p;
                if (_procHandles.TryGetValue(hObject, out p)) { try { p.Dispose(); } catch { } _procHandles.Remove(hObject); return true; }
            }
            return true;
        }
    }

    public static class CppStringExtensions
    {
        public static string Left(this string s, int count)
        {
            if (string.IsNullOrEmpty(s) || count <= 0) return string.Empty;
            return count >= s.Length ? s : s.Substring(0, count);
        }
        public static string Right(this string s, int count)
        {
            if (string.IsNullOrEmpty(s) || count <= 0) return string.Empty;
            return count >= s.Length ? s : s.Substring(s.Length - count);
        }
        public static int Compare(this string s, string other) { return string.CompareOrdinal(s ?? string.Empty, other ?? string.Empty); }
        public static int CompareNoCase(this string s, string other) { return string.Compare(s ?? string.Empty, other ?? string.Empty, StringComparison.OrdinalIgnoreCase); }
    }

    public class COORD
    {
        public short X;
        public short Y;
        public COORD() { }
        public COORD(int x, int y) { X = (short)x; Y = (short)y; }
    }

    public class STARTUPINFO
    {
        public int cb;
        public string lpReserved, lpDesktop, lpTitle;
        public uint dwX, dwY, dwXSize, dwYSize, dwXCountChars, dwYCountChars, dwFillAttribute, dwFlags;
        public int wShowWindow, cbReserved2;
        public object lpReserved2;
        public IntPtr hStdInput, hStdOutput, hStdError;
    }

    public class PROCESS_INFORMATION
    {
        public IntPtr hProcess, hThread;
        public uint dwProcessId, dwThreadId;
    }

    public sealed class POSITION { internal int Index; }

    public class CList<T, TArg>
    {
        private readonly List<T> _items = new List<T>();
        public void RemoveAll() { _items.Clear(); }
        public void AddTail(T value) { _items.Add(value); }
        public bool IsEmpty() { return _items.Count == 0; }
        public POSITION GetHeadPosition() { return _items.Count == 0 ? null : new POSITION { Index = 0 }; }
        public T GetNext(ref POSITION pos)
        {
            if (pos == null || pos.Index < 0 || pos.Index >= _items.Count) return default(T);
            T val = _items[pos.Index++];
            if (pos.Index >= _items.Count) pos = null;
            return val;
        }
    }

    public class CFileStatus { public string m_szFullName = string.Empty; public long m_size; }

    public class CFile : IDisposable
    {
        public const int modeRead = 0x0000;
        public const int modeWrite = 0x0001;
        public const int modeReadWrite = 0x0002;
        public const int modeCreate = 0x1000;
        public const int modeNoTruncate = 0x2000;
        public const int typeText = 0x4000;

        public static bool GetStatus(string fileName, CFileStatus status)
        {
            if (string.IsNullOrWhiteSpace(fileName)) return false;
            string clean = fileName.TrimEnd('\\');
            bool exists = File.Exists(fileName) || Directory.Exists(fileName) || (!string.IsNullOrEmpty(clean) && Directory.Exists(clean));
            if (exists && status != null) status.m_szFullName = fileName;
            return exists;
        }

        public virtual void Close() { }
        public virtual void Dispose() { Close(); }
    }

    public class CStdioFile : CFile
    {
        private StreamReader _reader;
        private StreamWriter _writer;
        public bool m_pStream { get { return _reader != null || _writer != null; } }

        public bool Open(string fileName, int openFlags)
        {
            Close();
            if (string.IsNullOrWhiteSpace(fileName)) return false;
            try
            {
                bool isWrite = (openFlags & modeWrite) != 0 || (openFlags & modeReadWrite) != 0 || (openFlags & modeCreate) != 0;
                if (!isWrite)
                {
                    if (!File.Exists(fileName)) return false;
                    _reader = new StreamReader(fileName);
                    return true;
                }
                bool append = (openFlags & modeNoTruncate) != 0;
                _writer = new StreamWriter(fileName, append);
                return true;
            }
            catch { Close(); return false; }
        }

        public bool ReadString(ref string rString)
        {
            if (_reader == null) { rString = string.Empty; return false; }
            string line = _reader.ReadLine();
            if (line == null) { rString = string.Empty; return false; }
            rString = line;
            return true;
        }

        public void WriteString(string text) { if (_writer != null && text != null) _writer.Write(text); }
        public void SeekToEnd() { if (_writer != null) _writer.BaseStream.Seek(0, SeekOrigin.End); }
        public void Flush() { if (_writer != null) _writer.Flush(); }
        public override void Close()
        {
            if (_reader != null) { try { _reader.Dispose(); } catch { } _reader = null; }
            if (_writer != null) { try { _writer.Dispose(); } catch { } _writer = null; }
        }
    }

    public class CTimeSpan
    {
        public TimeSpan Value { get; private set; }
        public CTimeSpan() { }
        public CTimeSpan(TimeSpan ts) { Value = ts; }
        public string Format(string fmt)
        {
            return string.Format(""{0}:{1:D2}:{2:D2}"", (int)Value.TotalHours, Value.Minutes, Value.Seconds);
        }
    }

    public class CTime
    {
        public DateTime Value { get; private set; }
        public CTime() { Value = DateTime.Now; }
        public CTime(DateTime dt) { Value = dt; }
        public static CTime GetCurrentTime() { return new CTime(DateTime.Now); }
        public static CTimeSpan operator -(CTime a, CTime b) { return new CTimeSpan((a != null ? a.Value : DateTime.Now) - (b != null ? b.Value : DateTime.Now)); }
        public string Format(string fmt)
        {
            if (string.IsNullOrEmpty(fmt)) return Value.ToString(CultureInfo.InvariantCulture);
            string netFmt = fmt.Replace(""%Y"", ""yyyy"").Replace(""%y"", ""yy"").Replace(""%m"", ""MM"").Replace(""%d"", ""dd"")
                .Replace(""%H"", ""HH"").Replace(""%#H"", ""H"").Replace(""%M"", ""mm"").Replace(""%S"", ""ss"");
            try { return Value.ToString(netFmt, CultureInfo.InvariantCulture); } catch { return Value.ToString(CultureInfo.InvariantCulture); }
        }
    }

    // MFC / ATL OLE DB compatibility shims backed by System.Data.OleDb for .NET Framework 4.8 migration
    public class CWinApp { }

    public class CFileFind
    {
        private string[] _entries = new string[0];
        private int _pos = -1;

        public bool FindFile(string pattern = ""*.*"")
        {
            _entries = new string[0];
            _pos = -1;
            if (string.IsNullOrWhiteSpace(pattern)) return false;
            try
            {
                string dir = Path.GetDirectoryName(pattern);
                string mask = Path.GetFileName(pattern);
                if (string.IsNullOrEmpty(dir)) dir = ""."";
                if (!Directory.Exists(dir)) return false;
                if (string.IsNullOrEmpty(mask)) mask = ""*.*"";
                _entries = Directory.GetFileSystemEntries(dir, mask);
                return _entries.Length > 0;
            }
            catch { return false; }
        }

        public bool FindNextFile()
        {
            _pos++;
            return _pos < _entries.Length - 1;
        }

        public string GetFileName()
        {
            if (_pos < 0 || _pos >= _entries.Length) return string.Empty;
            return Path.GetFileName(_entries[_pos]);
        }

        public bool IsDirectory()
        {
            if (_pos < 0 || _pos >= _entries.Length) return false;
            return Directory.Exists(_entries[_pos]);
        }
    }
");
            sb.AppendLine();
            sb.AppendLine("    public class CDataSource : IDisposable");
            sb.AppendLine("    {");
            sb.AppendLine("        public string ConnectionString { get; protected set; }");
            sb.AppendLine("        public OleDbConnection Connection { get; protected set; }");
            sb.AppendLine();
            sb.AppendLine("        public virtual int OpenFromInitializationString(string initString)");
            sb.AppendLine("        {");
            sb.AppendLine("            string clean = (initString ?? string.Empty).TrimEnd('\\0').Trim();");
            sb.AppendLine("            ConnectionString = clean;");
            sb.AppendLine("            if (string.IsNullOrEmpty(clean)) return unchecked((int)0x80070057);");
            sb.AppendLine("            try");
            sb.AppendLine("            {");
            sb.AppendLine("                Close();");
            sb.AppendLine("                Connection = new OleDbConnection(clean);");
            sb.AppendLine("                Connection.Open();");
            sb.AppendLine("                CDBErrorInfo.ClearLastError();");
            sb.AppendLine("                return 0;");
            sb.AppendLine("            }");
            sb.AppendLine("            catch (OleDbException ex)");
            sb.AppendLine("            {");
            sb.AppendLine("                CDBErrorInfo.SetLastError(ex.Message, ex.Source);");
            sb.AppendLine("                return ex.ErrorCode != 0 ? ex.ErrorCode : unchecked((int)0x80004005);");
            sb.AppendLine("            }");
            sb.AppendLine("            catch (Exception ex)");
            sb.AppendLine("            {");
            sb.AppendLine("                CDBErrorInfo.SetLastError(ex.Message, ex.Source);");
            sb.AppendLine("                return unchecked((int)0x80004005);");
            sb.AppendLine("            }");
            sb.AppendLine("        }");
            sb.AppendLine();
            sb.AppendLine("        public virtual void Close()");
            sb.AppendLine("        {");
            sb.AppendLine("            if (Connection != null)");
            sb.AppendLine("            {");
            sb.AppendLine("                try { Connection.Dispose(); } catch { }");
            sb.AppendLine("                Connection = null;");
            sb.AppendLine("            }");
            sb.AppendLine("        }");
            sb.AppendLine();
            sb.AppendLine("        public virtual void Dispose() { Close(); }");
            sb.AppendLine("    }");
            sb.AppendLine();
            sb.AppendLine("    public class CSession : IDisposable");
            sb.AppendLine("    {");
            sb.AppendLine("        public CDataSource DataSource { get; protected set; }");
            sb.AppendLine("        public OleDbTransaction Transaction { get; protected set; }");
            sb.AppendLine();
            sb.AppendLine("        public virtual int Open(CDataSource dataSource)");
            sb.AppendLine("        {");
            sb.AppendLine("            DataSource = dataSource;");
            sb.AppendLine("            return (dataSource != null && dataSource.Connection != null) ? 0 : unchecked((int)0x80004005);");
            sb.AppendLine("        }");
            sb.AppendLine();
            sb.AppendLine("        public virtual int StartTransaction()");
            sb.AppendLine("        {");
            sb.AppendLine("            if (DataSource == null || DataSource.Connection == null) return unchecked((int)0x80004005);");
            sb.AppendLine("            try { Transaction = DataSource.Connection.BeginTransaction(); return 0; }");
            sb.AppendLine("            catch (Exception ex) { CDBErrorInfo.SetLastError(ex.Message, ex.Source); return unchecked((int)0x80004005); }");
            sb.AppendLine("        }");
            sb.AppendLine();
            sb.AppendLine("        public virtual int Commit()");
            sb.AppendLine("        {");
            sb.AppendLine("            if (Transaction == null) return 0;");
            sb.AppendLine("            try { Transaction.Commit(); Transaction.Dispose(); Transaction = null; return 0; }");
            sb.AppendLine("            catch (Exception ex) { CDBErrorInfo.SetLastError(ex.Message, ex.Source); return unchecked((int)0x80004005); }");
            sb.AppendLine("        }");
            sb.AppendLine();
            sb.AppendLine("        public virtual int Abort()");
            sb.AppendLine("        {");
            sb.AppendLine("            if (Transaction == null) return 0;");
            sb.AppendLine("            try { Transaction.Rollback(); Transaction.Dispose(); Transaction = null; return 0; }");
            sb.AppendLine("            catch (Exception ex) { CDBErrorInfo.SetLastError(ex.Message, ex.Source); return unchecked((int)0x80004005); }");
            sb.AppendLine("        }");
            sb.AppendLine();
            sb.AppendLine("        public virtual void Close()");
            sb.AppendLine("        {");
            sb.AppendLine("            if (Transaction != null)");
            sb.AppendLine("            {");
            sb.AppendLine("                try { Transaction.Dispose(); } catch { }");
            sb.AppendLine("                Transaction = null;");
            sb.AppendLine("            }");
            sb.AppendLine("        }");
            sb.AppendLine();
            sb.AppendLine("        public virtual void Dispose() { Close(); }");
            sb.AppendLine("    }");
            sb.AppendLine();
            sb.AppendLine("    public class IErrorInfo");
            sb.AppendLine("    {");
            sb.AppendLine("        private readonly string _desc;");
            sb.AppendLine("        private readonly string _source;");
            sb.AppendLine();
            sb.AppendLine("        public IErrorInfo() : this(string.Empty, string.Empty) { }");
            sb.AppendLine("        public IErrorInfo(string desc, string source) { _desc = desc ?? string.Empty; _source = source ?? string.Empty; }");
            sb.AppendLine();
            sb.AppendLine("        public virtual int GetDescription(out string desc) { desc = _desc; return 0; }");
            sb.AppendLine("        public virtual int GetSource(out string src) { src = _source; return 0; }");
            sb.AppendLine("        public virtual void Release() { }");
            sb.AppendLine("    }");
            sb.AppendLine();
            sb.AppendLine("    public class CDBErrorInfo");
            sb.AppendLine("    {");
            sb.AppendLine("        [ThreadStatic]");
            sb.AppendLine("        private static string _lastErrorMessage;");
            sb.AppendLine("        [ThreadStatic]");
            sb.AppendLine("        private static string _lastErrorSource;");
            sb.AppendLine();
            sb.AppendLine("        public static void SetLastError(string message, string source)");
            sb.AppendLine("        {");
            sb.AppendLine("            _lastErrorMessage = message ?? string.Empty;");
            sb.AppendLine("            _lastErrorSource = source ?? string.Empty;");
            sb.AppendLine("        }");
            sb.AppendLine();
            sb.AppendLine("        public static void ClearLastError()");
            sb.AppendLine("        {");
            sb.AppendLine("            _lastErrorMessage = null;");
            sb.AppendLine("            _lastErrorSource = null;");
            sb.AppendLine("        }");
            sb.AppendLine();
            sb.AppendLine("        public virtual int GetErrorRecords(out uint count)");
            sb.AppendLine("        {");
            sb.AppendLine("            count = string.IsNullOrEmpty(_lastErrorMessage) ? 0u : 1u;");
            sb.AppendLine("            return 0;");
            sb.AppendLine("        }");
            sb.AppendLine();
            sb.AppendLine("        public virtual int GetAllErrorInfo(uint recordNum, uint lcid, out string desc, out string source, out Guid guid)");
            sb.AppendLine("        {");
            sb.AppendLine("            desc = _lastErrorMessage ?? string.Empty;");
            sb.AppendLine("            source = _lastErrorSource ?? string.Empty;");
            sb.AppendLine("            guid = Guid.Empty;");
            sb.AppendLine("            return 0;");
            sb.AppendLine("        }");
            sb.AppendLine();
            sb.AppendLine("        public virtual int GetAllErrorInfo(uint recordNum, uint lcid, out string desc, out string source)");
            sb.AppendLine("        {");
            sb.AppendLine("            desc = _lastErrorMessage ?? string.Empty;");
            sb.AppendLine("            source = _lastErrorSource ?? string.Empty;");
            sb.AppendLine("            return 0;");
            sb.AppendLine("        }");
            sb.AppendLine();
            sb.AppendLine("        public virtual int GetErrorInfo(uint recordNum, uint lcid, out IErrorInfo errInfo)");
            sb.AppendLine("        {");
            sb.AppendLine("            errInfo = string.IsNullOrEmpty(_lastErrorMessage) ? null : new IErrorInfo(_lastErrorMessage, _lastErrorSource);");
            sb.AppendLine("            return 0;");
            sb.AppendLine("        }");
            sb.AppendLine();
            sb.AppendLine("        public virtual int GetErrorInfo(uint recordNum, uint lcid, IErrorInfo errInfo) { return 0; }");
            sb.AppendLine("    }");
            sb.AppendLine();
            sb.AppendLine("    public class CDBPropSet");
            sb.AppendLine("    {");
            sb.AppendLine("        public int PropertySetId { get; set; }");
            sb.AppendLine("        public CDBPropSet() { }");
            sb.AppendLine("        public CDBPropSet(int propSetId) { PropertySetId = propSetId; }");
            sb.AppendLine("        public void SetGUID(int propSetId) { PropertySetId = propSetId; }");
            sb.AppendLine("        public void SetGUID(Guid guid) { }");
            sb.AppendLine("        public void AddProperty(int propId, object value) { }");
            sb.AppendLine("    }");
            sb.AppendLine();
            sb.AppendLine("    public class CNoAccessor { }");
            sb.AppendLine();
            sb.AppendLine("    public class CAccessor<TRow>");
            sb.AppendLine("    {");
            sb.AppendLine("        public TRow Row { get; set; }");
            sb.AppendLine("        public CAccessor()");
            sb.AppendLine("        {");
            sb.AppendLine("            if (!typeof(TRow).IsAbstract && typeof(TRow).GetConstructor(Type.EmptyTypes) != null)");
            sb.AppendLine("                Row = Activator.CreateInstance<TRow>();");
            sb.AppendLine("        }");
            sb.AppendLine("    }");
            sb.AppendLine();
            sb.AppendLine("    public class CCommand<TAccessor> : IDisposable");
            sb.AppendLine("    {");
            sb.AppendLine("        private OleDbCommand _command;");
            sb.AppendLine("        private OleDbDataReader _reader;");
            sb.AppendLine("        private CSession _session;");
            sb.AppendLine();
            sb.AppendLine("        public TAccessor Accessor { get; set; }");
            sb.AppendLine("        public CCommand()");
            sb.AppendLine("        {");
            sb.AppendLine("            if (!typeof(TAccessor).IsAbstract && typeof(TAccessor).GetConstructor(Type.EmptyTypes) != null)");
            sb.AppendLine("                Accessor = Activator.CreateInstance<TAccessor>();");
            sb.AppendLine("        }");
            sb.AppendLine();
            sb.AppendLine("        public object GetRow()");
            sb.AppendLine("        {");
            sb.AppendLine("            if (Accessor == null) return null;");
            sb.AppendLine("            PropertyInfo prop = Accessor.GetType().GetProperty(\"Row\");");
            sb.AppendLine("            return prop != null ? prop.GetValue(Accessor, null) : Accessor;");
            sb.AppendLine("        }");
            sb.AppendLine();
            sb.AppendLine("        private void PopulateRowFromReader()");
            sb.AppendLine("        {");
            sb.AppendLine("            if (_reader == null || _reader.IsClosed) return;");
            sb.AppendLine("            object row = GetRow();");
            sb.AppendLine("            if (row == null) return;");
            sb.AppendLine("            MethodInfo pop = row.GetType().GetMethod(\"PopulateFromDataReader\", new[] { typeof(IDataReader) });");
            sb.AppendLine("            if (pop != null) pop.Invoke(row, new object[] { _reader });");
            sb.AppendLine("        }");
            sb.AppendLine();
            sb.AppendLine("        public virtual int Open(CSession session, string sql = null, object propSet = null, object rowsAffected = null, bool bind = true)");
            sb.AppendLine("        {");
            sb.AppendLine("            Close();");
            sb.AppendLine("            _session = session;");
            sb.AppendLine("            if (session == null || session.DataSource == null || session.DataSource.Connection == null || string.IsNullOrWhiteSpace(sql))");
            sb.AppendLine("                return 0;");
            sb.AppendLine("            try");
            sb.AppendLine("            {");
            sb.AppendLine("                _command = new OleDbCommand(sql, session.DataSource.Connection, session.Transaction);");
            sb.AppendLine("                string trimmed = sql.TrimStart();");
            sb.AppendLine("                bool isQuery = trimmed.StartsWith(\"SELECT\", StringComparison.OrdinalIgnoreCase)");
            sb.AppendLine("                    || trimmed.StartsWith(\"WITH\", StringComparison.OrdinalIgnoreCase)");
            sb.AppendLine("                    || trimmed.StartsWith(\"EXEC\", StringComparison.OrdinalIgnoreCase)");
            sb.AppendLine("                    || trimmed.StartsWith(\"CALL\", StringComparison.OrdinalIgnoreCase);");
            sb.AppendLine("                if (isQuery) _reader = _command.ExecuteReader();");
            sb.AppendLine("                else _command.ExecuteNonQuery();");
            sb.AppendLine("                CDBErrorInfo.ClearLastError();");
            sb.AppendLine("                return 0;");
            sb.AppendLine("            }");
            sb.AppendLine("            catch (OleDbException ex)");
            sb.AppendLine("            {");
            sb.AppendLine("                CDBErrorInfo.SetLastError(ex.Message, ex.Source);");
            sb.AppendLine("                return ex.ErrorCode != 0 ? ex.ErrorCode : unchecked((int)0x80004005);");
            sb.AppendLine("            }");
            sb.AppendLine("            catch (Exception ex)");
            sb.AppendLine("            {");
            sb.AppendLine("                CDBErrorInfo.SetLastError(ex.Message, ex.Source);");
            sb.AppendLine("                return unchecked((int)0x80004005);");
            sb.AppendLine("            }");
            sb.AppendLine("        }");
            sb.AppendLine();
            sb.AppendLine("        public virtual int MoveFirst()");
            sb.AppendLine("        {");
            sb.AppendLine("            if (_reader == null)");
            sb.AppendLine("            {");
            sb.AppendLine("                if (_command == null || _session == null || _session.DataSource == null || _session.DataSource.Connection == null)");
            sb.AppendLine("                    return CppRuntime.DB_S_ENDOFROWSET;");
            sb.AppendLine("                try { _reader = _command.ExecuteReader(); } catch { return unchecked((int)0x80004005); }");
            sb.AppendLine("            }");
            sb.AppendLine("            if (_reader.Read()) { PopulateRowFromReader(); return 0; }");
            sb.AppendLine("            return CppRuntime.DB_S_ENDOFROWSET;");
            sb.AppendLine("        }");
            sb.AppendLine();
            sb.AppendLine("        public virtual int MoveNext()");
            sb.AppendLine("        {");
            sb.AppendLine("            if (_reader == null || _reader.IsClosed) return CppRuntime.DB_S_ENDOFROWSET;");
            sb.AppendLine("            if (_reader.Read()) { PopulateRowFromReader(); return 0; }");
            sb.AppendLine("            return CppRuntime.DB_S_ENDOFROWSET;");
            sb.AppendLine("        }");
            sb.AppendLine();
            sb.AppendLine("        public virtual int Insert(int accessor = 0) { return 0; }");
            sb.AppendLine("        public virtual int SetData(int accessor = 0) { return 0; }");
            sb.AppendLine("        public virtual int Delete() { return 0; }");
            sb.AppendLine();
            sb.AppendLine("        public virtual void Close()");
            sb.AppendLine("        {");
            sb.AppendLine("            if (_reader != null) { try { _reader.Dispose(); } catch { } _reader = null; }");
            sb.AppendLine("            if (_command != null) { try { _command.Dispose(); } catch { } _command = null; }");
            sb.AppendLine("        }");
            sb.AppendLine();
            sb.AppendLine("        public virtual void ReleaseCommand() { Close(); }");
            sb.AppendLine("        public virtual void Dispose() { Close(); }");
            sb.AppendLine("    }");
            sb.AppendLine("}");
            return sb.ToString();
        }

        public static string GenerateExternalBaseStubs(string rootNamespace, ProjectSymbolTable symbols)
        {
            return GenerateExternalBaseStubs(rootNamespace, symbols, null);
        }

        public static string GenerateExternalBaseStubs(string rootNamespace, ProjectSymbolTable symbols, ConversionOptions options)
        {
            var unresolvedBases = new HashSet<string>(StringComparer.Ordinal);
            foreach (var kv in symbols.Classes)
            {
                foreach (var b in kv.Value.BaseClasses)
                {
                    string clean = CppTypeMapper.CleanQualifiedName(b);
                    int lt = clean.IndexOf('<');
                    if (lt > 0) clean = clean.Substring(0, lt).Trim();
                    if (!symbols.Classes.ContainsKey(clean) && clean != "IDisposable" && clean != "object"
                        && clean != "CWinApp" && clean != "CDataSource" && clean != "CSession")
                    {
                        unresolvedBases.Add(clean);
                    }
                }
            }

            if (unresolvedBases.Count == 0) return string.Empty;

            bool includeLegacyEdsDb = (options != null && options.IncludeLegacyEdsDbStubs);
            string ns = string.IsNullOrWhiteSpace(rootNamespace) ? "ConvertedCpp" : rootNamespace.Trim();
            var sb = new StringBuilder();
            sb.AppendLine("// AUTO-GENERATED PLACEHOLDER STUBS for external C++ base classes not present in this batch.");
            sb.AppendLine("// Replace these with real converted base classes once included in the project.");
            sb.AppendLine("using System;");
            sb.AppendLine();
            sb.AppendLine("namespace " + ns);
            sb.AppendLine("{");
            foreach (var baseName in unresolvedBases)
            {
                sb.AppendLine("    public class " + CppTextUtils.SanitizeIdentifier(baseName));
                sb.AppendLine("    {");
                if (includeLegacyEdsDb)
                {
                    sb.AppendLine("        protected const int AlignmentCheckValue = 99999;");
                    sb.AppendLine("        protected const int MaximumNumberOfBuildings = 26;");
                    sb.AppendLine("        protected string building_name = string.Empty;");
                    sb.AppendLine("        private object _rowPtr;");
                    sb.AppendLine("        private int _rowIndex;");
                    sb.AppendLine();
                    sb.AppendLine("        protected object getRowPtr() { return _rowPtr; }");
                    sb.AppendLine("        protected int getRowIndex() { return _rowIndex; }");
                    sb.AppendLine("        protected void setRowPtr(int index, object ptr) { _rowIndex = index; _rowPtr = ptr; }");
                    sb.AppendLine("        protected void addNulls(string s, int len) { }");
                    sb.AppendLine("        protected void stripNulls(string s, int len) { }");
                }
                sb.AppendLine("    }");
                sb.AppendLine();
            }
            sb.AppendLine("}");
            return sb.ToString();
        }
    }
}
