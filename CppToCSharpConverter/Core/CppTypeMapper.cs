using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using CppToCSharpConverter.Models;

namespace CppToCSharpConverter.Core
{
    public class MappedTypeInfo
    {
        public string CSharpType { get; set; }
        public string ParamModifier { get; set; }
        public bool IsCppPointer { get; set; }
        public string PointedElementType { get; set; }
        public bool IsString { get; set; }
        public bool IsVoid { get; set; }

        public MappedTypeInfo()
        {
            CSharpType = "object";
            ParamModifier = string.Empty;
            PointedElementType = string.Empty;
        }
    }

    public class CppTypeMapper
    {
        private readonly ProjectSymbolTable _symbols;
        private readonly ConversionOptions _options;

        private static readonly Dictionary<string, string> PrimitiveMap = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            { "void", "void" },
            { "bool", "bool" },
            { "BOOL", "bool" },
            { "BOOLEAN", "bool" },
            { "char", "char" },
            { "signed char", "sbyte" },
            { "int8_t", "sbyte" },
            { "__int8", "sbyte" },
            { "INT8", "sbyte" },
            { "unsigned char", "byte" },
            { "uint8_t", "byte" },
            { "BYTE", "byte" },
            { "UCHAR", "byte" },
            { "UINT8", "byte" },
            { "wchar_t", "char" },
            { "WCHAR", "char" },
            { "TCHAR", "char" },
            { "OLECHAR", "char" },
            { "short", "short" },
            { "short int", "short" },
            { "signed short", "short" },
            { "int16_t", "short" },
            { "__int16", "short" },
            { "INT16", "short" },
            { "unsigned short", "ushort" },
            { "unsigned short int", "ushort" },
            { "uint16_t", "ushort" },
            { "WORD", "ushort" },
            { "USHORT", "ushort" },
            { "int", "int" },
            { "signed", "int" },
            { "signed int", "int" },
            { "long", "int" },
            { "long int", "int" },
            { "signed long", "int" },
            { "int32_t", "int" },
            { "__int32", "int" },
            { "INT", "int" },
            { "LONG", "int" },
            { "HRESULT", "int" },
            { "errno_t", "int" },
            { "DBROWCOUNT", "int" },
            { "DBROWSTATUS", "int" },
            { "unsigned", "uint" },
            { "unsigned int", "uint" },
            { "unsigned long", "uint" },
            { "unsigned long int", "uint" },
            { "uint32_t", "uint" },
            { "UINT", "uint" },
            { "ULONG", "uint" },
            { "DWORD", "uint" },
            { "LCID", "uint" },
            { "long long", "long" },
            { "long long int", "long" },
            { "signed long long", "long" },
            { "int64_t", "long" },
            { "__int64", "long" },
            { "INT64", "long" },
            { "LONGLONG", "long" },
            { "unsigned long long", "ulong" },
            { "unsigned long long int", "ulong" },
            { "uint64_t", "ulong" },
            { "unsigned __int64", "ulong" },
            { "UINT64", "ulong" },
            { "ULONGLONG", "ulong" },
            { "size_t", "int" },
            { "std::size_t", "int" },
            { "SIZE_T", "int" },
            { "ptrdiff_t", "int" },
            { "SSIZE_T", "int" },
            { "intptr_t", "IntPtr" },
            { "INT_PTR", "IntPtr" },
            { "LONG_PTR", "IntPtr" },
            { "uintptr_t", "UIntPtr" },
            { "UINT_PTR", "UIntPtr" },
            { "DWORD_PTR", "UIntPtr" },
            { "ULONG_PTR", "UIntPtr" },
            { "HANDLE", "IntPtr" },
            { "HWND", "IntPtr" },
            { "HMODULE", "IntPtr" },
            { "WPARAM", "IntPtr" },
            { "LPARAM", "IntPtr" },
            { "COLORREF", "uint" },
            { "GUID", "Guid" },
            { "IID", "Guid" },
            { "CLSID", "Guid" },
            { "UUID", "Guid" },
            { "FMTID", "Guid" },
            { "REFGUID", "Guid" },
            { "REFIID", "Guid" },
            { "REFCLSID", "Guid" },
            { "REFFMTID", "Guid" },
            { "LPGUID", "Guid" },
            { "float", "float" },
            { "FLOAT", "float" },
            { "double", "double" },
            { "DOUBLE", "double" },
            { "long double", "double" },
            { "std::string", "string" },
            { "std::string_view", "string" },
            { "string", "string" },
            { "std::wstring", "string" },
            { "std::wstring_view", "string" },
            { "wstring", "string" },
            { "CString", "string" },
            { "CStringA", "string" },
            { "CStringW", "string" },
            { "BSTR", "string" },
            { "LPCSTR", "string" },
            { "LPSTR", "string" },
            { "LPCTSTR", "string" },
            { "LPTSTR", "string" },
            { "LPCWSTR", "string" },
            { "LPWSTR", "string" },
            { "LPOLESTR", "string" },
            { "LPCOLESTR", "string" },
            { "LPVOID", "object" },
            { "LPCVOID", "object" },
            { "auto", "var" },
            { "std::stringstream", "StringBuilder" },
            { "std::ostringstream", "StringBuilder" },
            { "std::istringstream", "StringReader" },
            { "std::ifstream", "StreamReader" },
            { "std::ofstream", "StreamWriter" },
            { "std::ostream", "TextWriter" },
            { "std::istream", "TextReader" },
            { "FILE", "CppFileStream" }
        };

        public CppTypeMapper(ProjectSymbolTable symbols, ConversionOptions options)
        {
            _symbols = symbols ?? new ProjectSymbolTable();
            _options = options ?? new ConversionOptions();
        }

        public static bool IsKnownPrimitiveName(string cppType)
        {
            return !string.IsNullOrEmpty(cppType) && PrimitiveMap.ContainsKey(cppType.Trim());
        }

        public MappedTypeInfo MapType(string rawCppType, bool isParameter, bool isReturnType, CppClassModel currentClass)
        {
            return MapTypeInternal(rawCppType, isParameter, isReturnType, currentClass, 0);
        }

        private MappedTypeInfo MapTypeInternal(string rawCppType, bool isParameter, bool isReturnType, CppClassModel currentClass, int depth)
        {
            var info = new MappedTypeInfo();
            if (string.IsNullOrWhiteSpace(rawCppType) || depth > 8)
            {
                info.CSharpType = isReturnType ? "void" : "object";
                info.IsVoid = isReturnType;
                return info;
            }

            string t = NormalizeSpaces(rawCppType);

            t = Regex.Replace(t, @"\b(inline|extern|register|volatile|mutable|typename|__stdcall|__cdecl|__fastcall|WINAPI|APIENTRY|CALLBACK|AFX_API|DLL_EXPORT)\b", " ");
            t = Regex.Replace(t, @"\b(struct|class|enum)\s+(?=[A-Za-z_])", "");
            t = NormalizeSpaces(t);

            bool isRef = t.EndsWith("&");
            bool isRValueRef = t.EndsWith("&&");

            if (isRValueRef) t = t.Substring(0, t.Length - 2).Trim();
            else if (isRef) t = t.Substring(0, t.Length - 1).Trim();

            // Determine outer constness outside template angle brackets (so vector<const T*>& still gets 'ref')
            bool isOuterConst = Regex.IsMatch(StripTemplateAngleContents(t), @"\bconst\b");

            int pointerDepth = 0;
            while (t.EndsWith("*"))
            {
                pointerDepth++;
                t = t.Substring(0, t.Length - 1).Trim();
                t = Regex.Replace(t, @"\bconst$", "").Trim();
            }

            string baseWithoutConst = StripOuterConst(t);

            string expanded;
            if (_symbols.Typedefs.TryGetValue(baseWithoutConst, out expanded))
            {
                string rebuilt = (isOuterConst ? "const " : "")
                    + expanded
                    + new string('*', pointerDepth)
                    + (isRValueRef ? "&&" : (isRef ? "&" : ""));
                return MapTypeInternal(rebuilt, isParameter, isReturnType, currentClass, depth + 1);
            }

            if (pointerDepth > 0)
            {
                if (baseWithoutConst == "char" || baseWithoutConst == "wchar_t" || baseWithoutConst == "TCHAR" || baseWithoutConst == "unsigned char")
                {
                    info.CSharpType = (pointerDepth == 1) ? "string" : "string[]";
                    info.IsString = (pointerDepth == 1);
                }
                else if (baseWithoutConst == "void")
                {
                    info.CSharpType = "object";
                }
                else if (baseWithoutConst == "FILE")
                {
                    info.CSharpType = "CppFileStream";
                }
                else
                {
                    var elemInfo = MapTypeInternal(baseWithoutConst, false, false, currentClass, depth + 1);
                    if (pointerDepth == 1)
                    {
                        bool isKnownStruct = _symbols.IsKnownStruct(elemInfo.CSharpType, currentClass);
                        if (isKnownStruct || IsPrimitiveOrValueType(elemInfo.CSharpType))
                        {
                            info.CSharpType = "CppPointer<" + elemInfo.CSharpType + ">";
                            info.IsCppPointer = true;
                            info.PointedElementType = elemInfo.CSharpType;
                        }
                        else
                        {
                            string targetCs = _symbols.NeedsCompanionInterface(elemInfo.CSharpType)
                                ? ("I" + elemInfo.CSharpType)
                                : elemInfo.CSharpType;
                            info.CSharpType = targetCs;
                            info.PointedElementType = targetCs;
                        }
                    }
                    else
                    {
                        info.CSharpType = elemInfo.CSharpType + "[]";
                    }
                }

                if (isParameter && isRef && !isOuterConst && !isRValueRef)
                    info.ParamModifier = "ref";
                return info;
            }

            int ltIdx = baseWithoutConst.IndexOf('<');
            if (ltIdx > 0 && baseWithoutConst.EndsWith(">"))
            {
                string outer = baseWithoutConst.Substring(0, ltIdx).Trim();
                string inner = baseWithoutConst.Substring(ltIdx + 1, baseWithoutConst.Length - ltIdx - 2).Trim();
                List<string> args = CppTextUtils.SplitTopLevel(inner, ',', true);
                var mappedArgs = new List<string>();
                foreach (var a in args)
                {
                    mappedArgs.Add(MapTypeInternal(a, false, false, currentClass, depth + 1).CSharpType);
                }

                string stlMapped = MapStlContainer(outer, mappedArgs, args);
                if (stlMapped != null)
                {
                    info.CSharpType = stlMapped;
                    if (isParameter && isRef && !isOuterConst && !isRValueRef)
                        info.ParamModifier = "ref";
                    return info;
                }

                string cleanOuter = CleanQualifiedName(outer);
                info.CSharpType = cleanOuter + "<" + string.Join(", ", mappedArgs) + ">";
                if (isParameter && isRef && !isOuterConst && !isRValueRef)
                    info.ParamModifier = "ref";
                return info;
            }

            string mappedPrim;
            if (PrimitiveMap.TryGetValue(baseWithoutConst, out mappedPrim))
            {
                info.CSharpType = mappedPrim;
                info.IsVoid = (mappedPrim == "void");
                info.IsString = (mappedPrim == "string");
                if (isParameter && isRef && !isOuterConst && !isRValueRef && !info.IsVoid)
                    info.ParamModifier = "ref";
                return info;
            }

            string cleanType = CleanQualifiedName(baseWithoutConst);
            if (string.IsNullOrEmpty(cleanType))
            {
                info.CSharpType = "object";
            }
            else
            {
                if (currentClass != null
                    && !string.IsNullOrEmpty(currentClass.TemplateParams)
                    && string.Equals(cleanType, currentClass.Name, StringComparison.Ordinal)
                    && !cleanType.Contains("<"))
                {
                    cleanType += FormatTemplateArgList(currentClass.TemplateParams);
                }
                if (isParameter && _symbols.NeedsCompanionInterface(cleanType))
                    cleanType = "I" + cleanType;
                info.CSharpType = cleanType;
            }

            if (isParameter && isRef && !isOuterConst && !isRValueRef)
                info.ParamModifier = "ref";

            return info;
        }

        private static string StripTemplateAngleContents(string typeStr)
        {
            if (string.IsNullOrEmpty(typeStr) || !typeStr.Contains("<"))
                return typeStr ?? string.Empty;

            var sb = new StringBuilder(typeStr.Length);
            int angle = 0;
            for (int i = 0; i < typeStr.Length; i++)
            {
                char c = typeStr[i];
                if (c == '<') angle++;
                else if (c == '>' && angle > 0) angle--;
                else if (angle == 0) sb.Append(c);
            }
            return sb.ToString();
        }

        private static string StripOuterConst(string typeStr)
        {
            if (string.IsNullOrEmpty(typeStr)) return string.Empty;
            var sb = new StringBuilder(typeStr.Length);
            int angle = 0;
            int i = 0;
            while (i < typeStr.Length)
            {
                char c = typeStr[i];
                if (c == '<') { angle++; sb.Append(c); i++; continue; }
                if (c == '>' && angle > 0) { angle--; sb.Append(c); i++; continue; }
                if (angle == 0 && i + 5 <= typeStr.Length && typeStr.Substring(i, 5) == "const")
                {
                    bool leftOk = (i == 0 || (!char.IsLetterOrDigit(typeStr[i - 1]) && typeStr[i - 1] != '_'));
                    bool rightOk = (i + 5 == typeStr.Length || (!char.IsLetterOrDigit(typeStr[i + 5]) && typeStr[i + 5] != '_'));
                    if (leftOk && rightOk)
                    {
                        i += 5;
                        continue;
                    }
                }
                sb.Append(c);
                i++;
            }
            return NormalizeSpaces(sb.ToString());
        }

        public static bool IsPrimitiveOrValueType(string csType)
        {
            switch (csType)
            {
                case "bool":
                case "byte":
                case "sbyte":
                case "char":
                case "short":
                case "ushort":
                case "int":
                case "uint":
                case "long":
                case "ulong":
                case "float":
                case "double":
                case "decimal":
                    return true;
                default:
                    return false;
            }
        }

        public static string CleanQualifiedName(string name)
        {
            if (string.IsNullOrEmpty(name)) return string.Empty;
            string cleaned = name.Trim();
            if (cleaned.StartsWith("std::"))
                cleaned = cleaned.Substring(5);
            if (cleaned.StartsWith("::"))
                cleaned = cleaned.Substring(2);
            return cleaned.Replace("::", ".");
        }

        public static string NormalizeSpaces(string s)
        {
            if (string.IsNullOrEmpty(s)) return string.Empty;
            return Regex.Replace(s, @"\s+", " ").Trim();
        }

        private static string FormatTemplateArgList(string templateParams)
        {
            var parts = CppTextUtils.SplitTopLevel(templateParams, ',', true);
            var names = new List<string>();
            foreach (var p in parts)
            {
                string clean = Regex.Replace(p.Trim(), @"^(?:typename|class)\s+", "").Trim();
                int eq = clean.IndexOf('=');
                if (eq > 0) clean = clean.Substring(0, eq).Trim();
                if (!string.IsNullOrEmpty(clean)) names.Add(clean);
            }
            return names.Count > 0 ? "<" + string.Join(", ", names) + ">" : string.Empty;
        }

        private string MapStlContainer(string outer, List<string> mappedArgs, List<string> rawArgs)
        {
            string norm = outer.Replace("std::", "").Trim();
            switch (norm)
            {
                case "vector":
                case "deque":
                    return mappedArgs.Count >= 1 ? "List<" + mappedArgs[0] + ">" : "List<object>";
                case "list":
                    return mappedArgs.Count >= 1 ? "LinkedList<" + mappedArgs[0] + ">" : "LinkedList<object>";
                case "array":
                    return mappedArgs.Count >= 1 ? mappedArgs[0] + "[]" : "object[]";
                case "map":
                case "unordered_map":
                case "multimap":
                    return mappedArgs.Count >= 2 ? "Dictionary<" + mappedArgs[0] + ", " + mappedArgs[1] + ">" : "Dictionary<object, object>";
                case "set":
                case "unordered_set":
                    return mappedArgs.Count >= 1 ? "HashSet<" + mappedArgs[0] + ">" : "HashSet<object>";
                case "pair":
                    return mappedArgs.Count >= 2 ? "CppPair<" + mappedArgs[0] + ", " + mappedArgs[1] + ">" : "CppPair<object, object>";
                case "queue":
                    return mappedArgs.Count >= 1 ? "Queue<" + mappedArgs[0] + ">" : "Queue<object>";
                case "stack":
                    return mappedArgs.Count >= 1 ? "Stack<" + mappedArgs[0] + ">" : "Stack<object>";
                case "shared_ptr":
                case "unique_ptr":
                case "weak_ptr":
                case "auto_ptr":
                case "CComPtr":
                    return mappedArgs.Count >= 1 ? mappedArgs[0] : "object";
                case "optional":
                    return mappedArgs.Count >= 1 ? mappedArgs[0] : "object";
                case "function":
                    if (rawArgs.Count == 1)
                        return MapStdFunction(rawArgs[0]);
                    return "Delegate";
                default:
                    return null;
            }
        }

        private string MapStdFunction(string signature)
        {
            int pOpen = signature.IndexOf('(');
            int pClose = signature.LastIndexOf(')');
            if (pOpen < 0 || pClose <= pOpen) return "Delegate";

            string retRaw = signature.Substring(0, pOpen).Trim();
            string argsRaw = signature.Substring(pOpen + 1, pClose - pOpen - 1).Trim();
            string retCs = MapType(retRaw, false, true, null).CSharpType;

            var argTypes = new List<string>();
            if (!string.IsNullOrEmpty(argsRaw) && argsRaw != "void")
            {
                foreach (var a in CppTextUtils.SplitTopLevel(argsRaw, ',', true))
                {
                    argTypes.Add(MapType(a, false, false, null).CSharpType);
                }
            }

            if (retCs == "void")
            {
                return argTypes.Count == 0 ? "Action" : "Action<" + string.Join(", ", argTypes) + ">";
            }
            argTypes.Add(retCs);
            return "Func<" + string.Join(", ", argTypes) + ">";
        }
    }
}
