using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using CppToCSharpConverter.Models;

namespace CppToCSharpConverter.Core
{
    public class CppHeaderParser
    {
        private static readonly Regex ColumnMapBeginRegex = new Regex(@"BEGIN_COLUMN_MAP\s*\(\s*([A-Za-z_]\w*)\s*\)", RegexOptions.Compiled);
        private static readonly Regex ColumnEntryRegex = new Regex(@"COLUMN_ENTRY(?:_LENGTH|_STATUS|_LENGTH_STATUS|_EX)?\s*\(\s*(\d+)\s*,\s*([A-Za-z_]\w*)(?:\s*,(.*))?\)", RegexOptions.Compiled);
        private static readonly Regex ClassStartRegex = new Regex(@"^(class|struct)\s+(?:[A-Za-z_]\w*\s+)?([A-Za-z_]\w*)(?:\s*:\s*([^{;]+))?\s*$", RegexOptions.Compiled | RegexOptions.Singleline);
        private static readonly Regex TypedefStructStartRegex = new Regex(@"^typedef\s+(class|struct)\s*(?:([A-Za-z_]\w*)\s*)?(?:\s*:\s*([^{;]+))?\s*$", RegexOptions.Compiled | RegexOptions.Singleline);
        private static readonly Regex EnumStartRegex = new Regex(@"^enum(?:\s+(class|struct))?\s*([A-Za-z_]\w*)?(?:\s*:\s*([^{;]+))?\s*$", RegexOptions.Compiled);
        private static readonly Regex TypedefEnumStartRegex = new Regex(@"^typedef\s+enum(?:\s+(class|struct))?\s*([A-Za-z_]\w*)?(?:\s*:\s*([^{;]+))?\s*$", RegexOptions.Compiled);

        public void ParseHeader(string rawCode, CppSourceUnit unit)
        {
            ParseHeader(rawCode, unit, null, null);
        }

        public void ParseHeader(string rawCode, CppSourceUnit unit, IEnumerable<string> knownDefinedSymbols, IEnumerable<CppMacroDefine> knownMacros = null)
        {
            if (string.IsNullOrWhiteSpace(rawCode) || unit == null) return;

            string normalized = CppTextUtils.NormalizeLineEndings(rawCode);
            if (string.IsNullOrEmpty(unit.FileHeaderComment))
                unit.FileHeaderComment = CppTextUtils.ExtractLeadingBlockComment(normalized);

            var seeds = new List<string>(unit.PreprocessorSymbols);
            if (knownDefinedSymbols != null) seeds.AddRange(knownDefinedSymbols);

            HashSet<string> defined;
            string preprocessed = CppPreprocessor.Preprocess(normalized, unit, true, seeds, knownMacros ?? unit.Macros, out defined);
            foreach (var sym in defined)
            {
                if (!unit.PreprocessorSymbols.Contains(sym))
                    unit.PreprocessorSymbols.Add(sym);
            }
            ParseTopLevelBlock(preprocessed, unit);
        }

        public CppClassModel ParseInlineStruct(string structName, string rawBody)
        {
            var cls = new CppClassModel
            {
                Name = structName,
                IsStruct = true,
                Access = "public"
            };
            string noComments = CppTextUtils.StripComments(rawBody ?? string.Empty, true);
            ParseClassBody(noComments, cls);
            return cls;
        }

        public static List<CppParameterModel> ParseParameterList(string paramSection)
        {
            var list = new List<CppParameterModel>();
            if (string.IsNullOrWhiteSpace(paramSection) || paramSection.Trim() == "void")
                return list;

            var parts = CppTextUtils.SplitTopLevel(paramSection, ',', true);
            int unnamedIdx = 1;
            foreach (var rawPart in parts)
            {
                string p = rawPart.Trim();
                if (string.IsNullOrEmpty(p) || p == "...") continue;

                string defaultVal = string.Empty;
                int eqIdx = p.IndexOf('=');
                if (eqIdx > 0)
                {
                    defaultVal = p.Substring(eqIdx + 1).Trim();
                    p = p.Substring(0, eqIdx).Trim();
                }

                bool hadArrayBrackets = false;
                p = Regex.Replace(p, @"\[\s*[^\]]*\s*\]", m =>
                {
                    hadArrayBrackets = true;
                    return "";
                }).Trim();

                string cppType;
                string paramName;
                SplitParamTypeAndName(p, out cppType, out paramName);
                if (hadArrayBrackets && !cppType.EndsWith("*"))
                    cppType += "*";

                if (string.IsNullOrEmpty(paramName))
                    paramName = "arg" + (unnamedIdx++);

                list.Add(new CppParameterModel
                {
                    CppType = cppType,
                    Name = paramName,
                    DefaultValue = defaultVal,
                    IsConst = Regex.IsMatch(cppType, @"\bconst\b"),
                    IsPointer = cppType.Contains("*"),
                    IsReference = cppType.Contains("&")
                });
            }
            return list;
        }

        public static CppMethodModel TryParseMethodHeader(string header, string className, string access, bool isFreeFunction)
        {
            if (string.IsNullOrWhiteSpace(header)) return null;

            string work = header.Trim();
            work = Regex.Replace(work, @"__declspec\s*\([^)]*\)", " ");
            work = Regex.Replace(work, @"\bextern\s+""C""\s*", " ");
            work = Regex.Replace(work, @"\b(__stdcall|__cdecl|__fastcall|WINAPI|APIENTRY|PASCAL|EXPORT|AFX_EXT_CLASS)\b", " ");
            work = CppTypeMapper.NormalizeSpaces(work);

            var method = new CppMethodModel();
            method.ClassName = className ?? string.Empty;
            method.Access = access;

            Match tmpl = Regex.Match(work, @"^template\s*<([^>]*)>\s*");
            if (tmpl.Success)
            {
                method.TemplateParams = tmpl.Groups[1].Value.Trim();
                work = work.Substring(tmpl.Length).Trim();
            }

            int openParen = work.IndexOf('(');
            if (openParen < 0) return null;

            if (work.Substring(0, openParen).TrimEnd().EndsWith("operator"))
            {
                int secondOpen = work.IndexOf('(', openParen + 2);
                if (secondOpen > openParen) openParen = secondOpen;
            }

            int closeParen = CppTextUtils.FindMatchingDelimiter(work, openParen, '(', ')');
            if (closeParen < 0) return null;

            string prefix = work.Substring(0, openParen).Trim();
            string paramSection = work.Substring(openParen + 1, closeParen - openParen - 1).Trim();
            string suffix = work.Substring(closeParen + 1).Trim();

            if (Regex.IsMatch(suffix, @"=\s*0\b"))
                method.IsPureVirtual = true;
            if (Regex.IsMatch(suffix, @"=\s*delete\b"))
                method.IsDeleted = true;
            if (Regex.IsMatch(suffix, @"=\s*default\b"))
                method.IsDefaulted = true;

            int colonIdx = FindTopLevelColon(suffix);
            string postParenQualifiers = colonIdx >= 0 ? suffix.Substring(0, colonIdx).Trim() : suffix;
            if (colonIdx >= 0)
                method.InitializerList = suffix.Substring(colonIdx + 1).Trim();

            if (Regex.IsMatch(postParenQualifiers, @"\bconst\b"))
                method.IsConstMethod = true;
            if (Regex.IsMatch(postParenQualifiers, @"\boverride\b"))
                method.IsOverride = true;

            if (Regex.IsMatch(prefix, @"\bvirtual\b"))
            {
                method.IsVirtual = true;
                prefix = Regex.Replace(prefix, @"\bvirtual\b", " ").Trim();
            }
            if (Regex.IsMatch(prefix, @"\bstatic\b"))
            {
                method.IsStatic = true;
                prefix = Regex.Replace(prefix, @"\bstatic\b", " ").Trim();
            }
            prefix = Regex.Replace(prefix, @"\b(inline|explicit|extern|constexpr)\b", " ").Trim();
            prefix = CppTypeMapper.NormalizeSpaces(prefix);

            string qualifiedName;
            string returnType;
            SplitReturnTypeAndMethodName(prefix, out returnType, out qualifiedName);

            if (string.IsNullOrEmpty(qualifiedName)) return null;

            int scopeIdx = qualifiedName.LastIndexOf("::", StringComparison.Ordinal);
            if (scopeIdx >= 0)
            {
                string fullQual = qualifiedName.Substring(0, scopeIdx).Trim();
                method.QualifierPath = StripTemplateArgsFromQualifiers(fullQual);
                int prevScope = method.QualifierPath.LastIndexOf("::", StringComparison.Ordinal);
                method.ClassName = prevScope >= 0
                    ? method.QualifierPath.Substring(prevScope + 2).Trim()
                    : method.QualifierPath;
                method.Name = qualifiedName.Substring(scopeIdx + 2).Trim();
            }
            else
            {
                method.Name = qualifiedName;
            }

            if (method.Name.StartsWith("~"))
            {
                method.IsDestructor = true;
                method.ReturnCppType = "void";
            }
            else if (!isFreeFunction && !string.IsNullOrEmpty(method.ClassName) && string.Equals(method.Name, method.ClassName, StringComparison.Ordinal))
            {
                method.IsConstructor = true;
                method.ReturnCppType = string.Empty;
            }
            else
            {
                method.IsOperator = method.Name.StartsWith("operator");
                method.ReturnCppType = string.IsNullOrEmpty(returnType) ? "void" : returnType;
            }

            method.Parameters = ParseParameterList(paramSection);
            return method;
        }

        private static string StripTemplateArgsFromQualifiers(string qualifier)
        {
            if (string.IsNullOrEmpty(qualifier) || !qualifier.Contains("<"))
                return qualifier;

            var sb = new StringBuilder(qualifier.Length);
            int angle = 0;
            for (int i = 0; i < qualifier.Length; i++)
            {
                char c = qualifier[i];
                if (c == '<') angle++;
                else if (c == '>' && angle > 0) angle--;
                else if (angle == 0) sb.Append(c);
            }
            return sb.ToString().Trim();
        }

        private static void SplitReturnTypeAndMethodName(string prefix, out string returnType, out string methodName)
        {
            returnType = string.Empty;
            methodName = string.Empty;
            if (string.IsNullOrWhiteSpace(prefix)) return;

            Match opMatch = Regex.Match(prefix, @"^(.*?)((?:(?:[A-Za-z_]\w*(?:<[^>]*>)?::)*)operator\s*(?:<<=|>>=|<<|>>|<=|>=|==|!=|\+\+|--|\+=|-=|\*=|/=|&&|\|\||\[\]|\(\)|[+\-*/%^&|~!=<>]))\s*$");
            if (opMatch.Success)
            {
                returnType = opMatch.Groups[1].Value.Trim();
                methodName = CppTypeMapper.NormalizeSpaces(opMatch.Groups[2].Value);
                return;
            }

            // Capture full multi-segment qualified name (e.g. Ns::Outer::Inner::Method or Outer<T>::Inner::Method)
            int end = prefix.Length - 1;
            while (end >= 0 && char.IsWhiteSpace(prefix[end])) end--;
            if (end < 0) return;

            int pos = end;
            while (pos >= 0)
            {
                // Expect identifier (optionally starting with ~)
                int idEnd = pos;
                while (pos >= 0 && (char.IsLetterOrDigit(prefix[pos]) || prefix[pos] == '_')) pos--;
                if (pos == idEnd) break;

                if (pos >= 0 && prefix[pos] == '~')
                {
                    pos--;
                    int qStart = pos + 1;
                    // Check if preceded by "::"
                    if (pos >= 1 && prefix[pos] == ':' && prefix[pos - 1] == ':')
                    {
                        pos -= 2;
                        continue;
                    }
                    methodName = prefix.Substring(qStart, end - qStart + 1).Trim();
                    returnType = prefix.Substring(0, qStart).Trim();
                    return;
                }

                // Check if preceded by "::"
                int check = pos;
                while (check >= 0 && char.IsWhiteSpace(prefix[check])) check--;
                if (check >= 1 && prefix[check] == ':' && prefix[check - 1] == ':')
                {
                    pos = check - 2;
                    while (pos >= 0 && char.IsWhiteSpace(prefix[pos])) pos--;
                    if (pos >= 0 && prefix[pos] == '>')
                    {
                        int angle = 1;
                        pos--;
                        while (pos >= 0 && angle > 0)
                        {
                            if (prefix[pos] == '>') angle++;
                            else if (prefix[pos] == '<') angle--;
                            pos--;
                        }
                        while (pos >= 0 && char.IsWhiteSpace(prefix[pos])) pos--;
                    }
                    continue;
                }

                int startIdx = pos + 1;
                methodName = prefix.Substring(startIdx, end - startIdx + 1).Trim();
                returnType = prefix.Substring(0, startIdx).Trim();
                return;
            }
        }

        private static void SplitParamTypeAndName(string rawParam, out string cppType, out string paramName)
        {
            string norm = CppTypeMapper.NormalizeSpaces(rawParam);
            if (norm.EndsWith("*") || norm.EndsWith("&") || norm.EndsWith(">"))
            {
                cppType = norm;
                paramName = string.Empty;
                return;
            }

            Match lastTokenMatch = Regex.Match(norm, @"^(.*?)([A-Za-z_]\w*)$");
            if (!lastTokenMatch.Success)
            {
                cppType = norm;
                paramName = string.Empty;
                return;
            }

            string before = lastTokenMatch.Groups[1].Value.Trim();
            string candidateName = lastTokenMatch.Groups[2].Value.Trim();

            if (string.IsNullOrEmpty(before) || IsCppTypeKeyword(candidateName) || before == "const" || before == "unsigned" || before == "signed" || before == "long" || before == "short")
            {
                cppType = norm;
                paramName = string.Empty;
            }
            else
            {
                cppType = before;
                paramName = candidateName;
            }
        }

        private static bool IsCppTypeKeyword(string token)
        {
            switch (token)
            {
                case "void":
                case "bool":
                case "BOOL":
                case "char":
                case "short":
                case "int":
                case "long":
                case "float":
                case "double":
                case "unsigned":
                case "signed":
                case "const":
                case "size_t":
                case "DWORD":
                case "WORD":
                case "BYTE":
                case "LPCSTR":
                case "LPCTSTR":
                case "LPSTR":
                case "LPTSTR":
                case "CString":
                case "string":
                    return true;
                default:
                    return false;
            }
        }

        private void ParseFieldDeclaration(string stmt, string access, CppClassModel cls)
        {
            if (string.IsNullOrWhiteSpace(stmt)) return;

            // Skip forward declarations like "class Foo;", "struct Bar;", "enum Baz;"
            if (Regex.IsMatch(stmt, @"^(?:class|struct|enum|union|typedef|friend)\b"))
            {
                if (stmt.StartsWith("typedef ")) return;
                if (!stmt.Contains("=") && !stmt.Contains("{")) return;
            }

            // Function pointer field: e.g. "void (*callback)(int, double)"
            Match fnPtrMatch = Regex.Match(stmt, @"^(.+?)\(\s*\*\s*([A-Za-z_]\w*)\s*\)\s*\(([^)]*)\)(?:\s*=\s*(.+))?$");
            if (fnPtrMatch.Success)
            {
                string retCpp = fnPtrMatch.Groups[1].Value.Trim();
                string fieldName = fnPtrMatch.Groups[2].Value.Trim();
                string argsCpp = fnPtrMatch.Groups[3].Value.Trim();
                string initVal = fnPtrMatch.Groups[4].Success ? fnPtrMatch.Groups[4].Value.Trim() : string.Empty;
                cls.Fields.Add(new CppFieldModel
                {
                    Name = fieldName,
                    CppType = "std::function<" + retCpp + "(" + argsCpp + ")>",
                    Access = access,
                    Initializer = initVal
                });
                return;
            }

            bool isStatic = Regex.IsMatch(stmt, @"\bstatic\b");
            bool isConst = Regex.IsMatch(stmt, @"\bconst\b");
            string clean = Regex.Replace(stmt, @"\b(static|mutable|volatile)\b", " ");
            clean = CppTypeMapper.NormalizeSpaces(clean);

            var declarators = CppTextUtils.SplitTopLevel(clean, ',', true);
            if (declarators.Count == 0) return;

            string first = declarators[0].Trim();
            // Strip C++ bitfield width (e.g., "unsigned int flags : 4" -> "unsigned int flags")
            first = Regex.Replace(first, @"\s*:\s*\d+\s*$", "").Trim();
            string initFirst = string.Empty;
            int eqFirst = first.IndexOf('=');
            if (eqFirst > 0)
            {
                initFirst = first.Substring(eqFirst + 1).Trim();
                first = first.Substring(0, eqFirst).Trim();
            }
            else
            {
                // Handle C++11 brace-initialized field "int x{0}"
                int braceInit = first.IndexOf('{');
                if (braceInit > 0 && first.EndsWith("}"))
                {
                    initFirst = first.Substring(braceInit + 1, first.Length - braceInit - 2).Trim();
                    first = first.Substring(0, braceInit).Trim();
                }
            }

            var dimsFirst = new List<string>();
            first = ExtractArrayDims(first, dimsFirst);

            Match m = Regex.Match(first, @"^(.+?)([\s*&]+)([A-Za-z_]\w*)$");
            if (!m.Success) return;

            string baseType = m.Groups[1].Value.Trim();
            string ptrPart = m.Groups[2].Value.Replace(" ", "");
            string firstName = m.Groups[3].Value.Trim();

            cls.Fields.Add(new CppFieldModel
            {
                Name = firstName,
                CppType = baseType + ptrPart,
                Access = access,
                IsStatic = isStatic,
                IsConst = isConst,
                IsPointer = ptrPart.Contains("*"),
                ArrayDimensions = dimsFirst,
                Initializer = initFirst
            });

            for (int i = 1; i < declarators.Count; i++)
            {
                string d = declarators[i].Trim();
                if (string.IsNullOrEmpty(d)) continue;
                d = Regex.Replace(d, @"\s*:\s*\d+\s*$", "").Trim();
                string init = string.Empty;
                int eq = d.IndexOf('=');
                if (eq > 0)
                {
                    init = d.Substring(eq + 1).Trim();
                    d = d.Substring(0, eq).Trim();
                }
                else
                {
                    int bInit = d.IndexOf('{');
                    if (bInit > 0 && d.EndsWith("}"))
                    {
                        init = d.Substring(bInit + 1, d.Length - bInit - 2).Trim();
                        d = d.Substring(0, bInit).Trim();
                    }
                }
                var dims = new List<string>();
                d = ExtractArrayDims(d, dims);

                string p = string.Empty;
                while (d.StartsWith("*") || d.StartsWith("&"))
                {
                    p += d[0];
                    d = d.Substring(1).Trim();
                }

                if (Regex.IsMatch(d, @"^[A-Za-z_]\w*$"))
                {
                    cls.Fields.Add(new CppFieldModel
                    {
                        Name = d,
                        CppType = baseType + p,
                        Access = access,
                        IsStatic = isStatic,
                        IsConst = isConst,
                        IsPointer = p.Contains("*"),
                        ArrayDimensions = dims,
                        Initializer = init
                    });
                }
            }
        }

        private static string ExtractArrayDims(string decl, List<string> dims)
        {
            return Regex.Replace(decl, @"\[\s*([^\]]*)\s*\]", m =>
            {
                dims.Add(m.Groups[1].Value.Trim());
                return "";
            }).Trim();
        }

        private static int FindTopLevelColon(string text)
        {
            int paren = 0;
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (c == '(') paren++;
                else if (c == ')' && paren > 0) paren--;
                else if (c == ':' && paren == 0)
                {
                    if (i + 1 < text.Length && text[i + 1] == ':') { i++; continue; }
                    return i;
                }
            }
            return -1;
        }

        public static int FindNextTopLevelStatementDelimiter(string text, int start)
        {
            int paren = 0;
            int bracket = 0;
            bool inString = false;
            bool inChar = false;
            bool inLineComment = false;
            bool inBlockComment = false;
            bool sawEqual = false;
            bool sawClosingParen = false;
            bool inCtorInitList = false;

            for (int i = start; i < text.Length; i++)
            {
                char c = text[i];
                char prev = (i > 0) ? text[i - 1] : '\0';
                char next = (i + 1 < text.Length) ? text[i + 1] : '\0';
                if (inLineComment) { if (c == '\n') inLineComment = false; continue; }
                if (inBlockComment) { if (c == '*' && next == '/') { inBlockComment = false; i++; } continue; }
                if (inString)
                {
                    if (c == '\\') i++;
                    else if (c == '"') inString = false;
                    continue;
                }
                if (inChar)
                {
                    if (c == '\\') i++;
                    else if (c == '\'') inChar = false;
                    continue;
                }
                if (c == '/' && next == '/') { inLineComment = true; i++; continue; }
                if (c == '/' && next == '*') { inBlockComment = true; i++; continue; }
                if (c == '"') { inString = true; continue; }
                if (c == '\'') { inChar = true; continue; }

                if (c == '(') paren++;
                else if (c == ')' && paren > 0)
                {
                    paren--;
                    if (paren == 0) sawClosingParen = true;
                }
                else if (c == '[') bracket++;
                else if (c == ']' && bracket > 0) bracket--;
                else if (paren == 0 && bracket == 0)
                {
                    if (c == '=' && next != '=' && prev != '=' && prev != '!' && prev != '<' && prev != '>')
                    {
                        sawEqual = true;
                    }
                    else if (c == ':' && sawClosingParen && !sawEqual)
                    {
                        if (next == ':')
                        {
                            i++;
                        }
                        else
                        {
                            inCtorInitList = true;
                        }
                    }
                    else if (c == ';')
                    {
                        return i;
                    }
                    else if (c == '{')
                    {
                        if (sawEqual || IsBraceFieldOrMemberInitializer(text, start, i, inCtorInitList))
                        {
                            int close = CppTextUtils.FindMatchingDelimiter(text, i, '{', '}');
                            if (close > i)
                            {
                                i = close;
                                continue;
                            }
                        }
                        return i;
                    }
                }
            }
            return -1;
        }

        private static bool IsBraceFieldOrMemberInitializer(string text, int stmtStart, int braceIdx, bool inCtorInitList)
        {
            if (inCtorInitList)
            {
                int close = CppTextUtils.FindMatchingDelimiter(text, braceIdx, '{', '}');
                if (close > braceIdx)
                {
                    int k = close + 1;
                    while (k < text.Length && char.IsWhiteSpace(text[k])) k++;
                    if (k < text.Length && (text[k] == ',' || text[k] == '{'))
                        return true;
                }
                return false;
            }

            string before = text.Substring(stmtStart, braceIdx - stmtStart).Trim();
            if (string.IsNullOrEmpty(before)) return false;
            if (before.Contains("(")) return false;
            if (Regex.IsMatch(before, @"\b(class|struct|enum|union|namespace|extern|typedef)\b")) return false;

            int closeBrace = CppTextUtils.FindMatchingDelimiter(text, braceIdx, '{', '}');
            if (closeBrace > braceIdx)
            {
                int k = closeBrace + 1;
                while (k < text.Length && char.IsWhiteSpace(text[k])) k++;
                if (k < text.Length && (text[k] == ';' || text[k] == ','))
                    return true;
            }
            return false;
        }

        private static int SkipWhitespaceAndSemicolons(string text, int pos)
        {
            while (pos < text.Length && (char.IsWhiteSpace(text[pos]) || text[pos] == ';'))
                pos++;
            return pos;
        }

        private static bool MatchesKeywordAt(string text, int pos, string keyword)
        {
            if (pos + keyword.Length > text.Length) return false;
            if (!text.Substring(pos, keyword.Length).Equals(keyword, StringComparison.Ordinal)) return false;
            if (pos + keyword.Length < text.Length && (char.IsLetterOrDigit(text[pos + keyword.Length]) || text[pos + keyword.Length] == '_'))
                return false;
            return true;
        }

        public static CppClassModel FindClassInUnit(CppSourceUnit unit, string qualifierPath, string className)
        {
            if (unit == null) return null;
            if (!string.IsNullOrEmpty(qualifierPath) && qualifierPath.Contains("::"))
            {
                string[] segs = qualifierPath.Split(new[] { "::" }, StringSplitOptions.RemoveEmptyEntries);
                for (int startIdx = 0; startIdx < segs.Length; startIdx++)
                {
                    CppClassModel cur = null;
                    foreach (var cls in unit.Classes)
                    {
                        if (string.Equals(cls.Name, segs[startIdx], StringComparison.Ordinal))
                        {
                            cur = cls;
                            break;
                        }
                    }
                    if (cur == null) continue;
                    for (int j = startIdx + 1; j < segs.Length && cur != null; j++)
                    {
                        CppClassModel child = null;
                        foreach (var nested in cur.NestedTypes)
                        {
                            if (string.Equals(nested.Name, segs[j], StringComparison.Ordinal))
                            {
                                child = nested;
                                break;
                            }
                        }
                        cur = child;
                    }
                    if (cur != null) return cur;
                }
            }

            foreach (var cls in unit.Classes)
            {
                if (string.Equals(cls.Name, className, StringComparison.Ordinal))
                    return cls;
            }
            return null;
        }

        private static void AttachHeaderMethodToUnit(CppMethodModel impl, CppSourceUnit unit)
        {
            if (string.IsNullOrEmpty(impl.ClassName))
            {
                AttachFreeFunctionPrototypeOrImpl(impl, unit);
                return;
            }

            CppClassModel targetClass = FindClassInUnit(unit, impl.QualifierPath, impl.ClassName);
            if (targetClass == null)
            {
                unit.FreeFunctions.Add(impl);
                return;
            }

            CppMethodModel matchedProto = FindMatchingMethodPrototype(targetClass, impl);
            if (matchedProto != null)
            {
                matchedProto.RawBody = impl.RawBody;
                matchedProto.HasBody = true;
                matchedProto.InitializerList = impl.InitializerList;
                for (int i = 0; i < matchedProto.Parameters.Count && i < impl.Parameters.Count; i++)
                {
                    if (!string.IsNullOrEmpty(impl.Parameters[i].Name) && !impl.Parameters[i].Name.StartsWith("arg"))
                        matchedProto.Parameters[i].Name = impl.Parameters[i].Name;
                }
                return;
            }

            if (!string.IsNullOrEmpty(targetClass.TemplateParams)
                && string.Equals(impl.TemplateParams, targetClass.TemplateParams, StringComparison.Ordinal))
            {
                impl.TemplateParams = string.Empty;
            }

            targetClass.Methods.Add(impl);
        }

        public static void AttachFreeFunctionPrototypeOrImpl(CppMethodModel candidate, CppSourceUnit unit)
        {
            if (candidate == null || unit == null) return;
            CppMethodModel matched = null;
            foreach (var existing in unit.FreeFunctions)
            {
                if (!string.Equals(existing.Name, candidate.Name, StringComparison.Ordinal)) continue;
                if (existing.Parameters.Count != candidate.Parameters.Count) continue;
                if (ProjectSymbolTable.ParametersMatch(existing.Parameters, candidate.Parameters))
                {
                    matched = existing;
                    break;
                }
                if (matched == null) matched = existing;
            }

            if (matched != null)
            {
                if (candidate.HasBody && !matched.HasBody)
                {
                    matched.RawBody = candidate.RawBody;
                    matched.HasBody = true;
                }
                for (int i = 0; i < matched.Parameters.Count && i < candidate.Parameters.Count; i++)
                {
                    if (!string.IsNullOrEmpty(candidate.Parameters[i].Name) && !candidate.Parameters[i].Name.StartsWith("arg"))
                        matched.Parameters[i].Name = candidate.Parameters[i].Name;
                    if (string.IsNullOrWhiteSpace(matched.Parameters[i].DefaultValue) && !string.IsNullOrWhiteSpace(candidate.Parameters[i].DefaultValue))
                        matched.Parameters[i].DefaultValue = candidate.Parameters[i].DefaultValue;
                }
                return;
            }

            unit.FreeFunctions.Add(candidate);
        }

        public static CppMethodModel FindMatchingMethodPrototype(CppClassModel targetClass, CppMethodModel impl)
        {
            if (targetClass == null || impl == null) return null;

            CppMethodModel fallbackMatch = null;
            foreach (var existing in targetClass.Methods)
            {
                bool sameName = (existing.IsDestructor && impl.IsDestructor)
                    || string.Equals(existing.Name, impl.Name, StringComparison.Ordinal);

                if (!sameName || existing.HasBody || existing.Parameters.Count != impl.Parameters.Count)
                    continue;

                if (ProjectSymbolTable.ParametersMatch(existing.Parameters, impl.Parameters))
                    return existing;

                if (fallbackMatch == null)
                    fallbackMatch = existing;
            }
            return fallbackMatch;
        }

        private void ParseTopLevelBlock(string code, CppSourceUnit unit)
        {
            string noComments = CppTextUtils.StripComments(code, true);
            int pos = 0;
            int len = noComments.Length;

            while (pos < len)
            {
                pos = SkipWhitespaceAndSemicolons(noComments, pos);
                if (pos >= len) break;

                if (MatchesKeywordAt(noComments, pos, "namespace"))
                {
                    int braceIdx = noComments.IndexOf('{', pos);
                    if (braceIdx > pos)
                    {
                        string nsHeader = noComments.Substring(pos + 9, braceIdx - (pos + 9)).Trim();
                        int closeBrace = CppTextUtils.FindMatchingDelimiter(noComments, braceIdx, '{', '}');
                        if (closeBrace > braceIdx)
                        {
                            if (!string.IsNullOrEmpty(nsHeader))
                                unit.Namespaces.Add(nsHeader);
                            string inner = noComments.Substring(braceIdx + 1, closeBrace - braceIdx - 1);
                            ParseTopLevelBlock(inner, unit);
                            pos = closeBrace + 1;
                            continue;
                        }
                    }
                }

                if (MatchesKeywordAt(noComments, pos, "extern"))
                {
                    int braceIdx = noComments.IndexOf('{', pos);
                    int semiIdx = noComments.IndexOf(';', pos);
                    if (braceIdx > pos && (semiIdx < 0 || braceIdx < semiIdx))
                    {
                        int closeBrace = CppTextUtils.FindMatchingDelimiter(noComments, braceIdx, '{', '}');
                        if (closeBrace > braceIdx)
                        {
                            string inner = noComments.Substring(braceIdx + 1, closeBrace - braceIdx - 1);
                            ParseTopLevelBlock(inner, unit);
                            pos = closeBrace + 1;
                            continue;
                        }
                    }
                }

                int nextDelim = FindNextTopLevelStatementDelimiter(noComments, pos);
                if (nextDelim < 0) break;

                string header = noComments.Substring(pos, nextDelim - pos).Trim();
                char delim = noComments[nextDelim];

                if (delim == '{')
                {
                    int closeBrace = CppTextUtils.FindMatchingDelimiter(noComments, nextDelim, '{', '}');
                    if (closeBrace < 0) break;

                    string body = noComments.Substring(nextDelim + 1, closeBrace - nextDelim - 1);
                    string extractedTemplateParams;
                    string compactHeader = StripDeclspecAndTemplate(CppTypeMapper.NormalizeSpaces(header), out extractedTemplateParams);

                    Match classMatch = ClassStartRegex.Match(compactHeader);
                    if (classMatch.Success)
                    {
                        var cls = ParseClassOrStruct(classMatch, extractedTemplateParams, body, "public");
                        unit.Classes.Add(cls);
                        pos = closeBrace + 1;
                        pos = SkipWhitespaceAndSemicolons(noComments, pos);
                        continue;
                    }

                    Match tdStructMatch = TypedefStructStartRegex.Match(compactHeader);
                    if (tdStructMatch.Success)
                    {
                        pos = closeBrace + 1;
                        int afterSemi = noComments.IndexOf(';', pos);
                        string alias = string.Empty;
                        if (afterSemi >= pos)
                        {
                            alias = noComments.Substring(pos, afterSemi - pos).Trim();
                            pos = afterSemi + 1;
                        }
                        string tagName = tdStructMatch.Groups[2].Success ? tdStructMatch.Groups[2].Value.Trim() : string.Empty;
                        string finalName = Regex.IsMatch(alias, @"^[A-Za-z_]\w*$") ? alias : (!string.IsNullOrEmpty(tagName) ? tagName : "AnonymousStruct");
                        var cls = ParseClassOrStructParts(extractedTemplateParams, tdStructMatch.Groups[1].Value == "struct", finalName, tdStructMatch.Groups[3].Value, body, "public");
                        unit.Classes.Add(cls);
                        if (!string.IsNullOrEmpty(tagName) && !string.IsNullOrEmpty(alias) && tagName != finalName)
                            unit.Typedefs.Add(new CppTypedefModel { Alias = finalName, UnderlyingCppType = tagName });
                        continue;
                    }

                    Match enumMatch = EnumStartRegex.Match(compactHeader);
                    if (enumMatch.Success)
                    {
                        var en = ParseEnum(enumMatch, body, "public");
                        unit.Enums.Add(en);
                        pos = closeBrace + 1;
                        pos = SkipWhitespaceAndSemicolons(noComments, pos);
                        continue;
                    }

                    Match tdEnumMatch = TypedefEnumStartRegex.Match(compactHeader);
                    if (tdEnumMatch.Success)
                    {
                        var en = ParseEnum(tdEnumMatch, body, "public");
                        pos = closeBrace + 1;
                        int afterSemi = noComments.IndexOf(';', pos);
                        if (afterSemi >= pos)
                        {
                            string alias = noComments.Substring(pos, afterSemi - pos).Trim();
                            if (Regex.IsMatch(alias, @"^[A-Za-z_]\w*$"))
                                en.Name = alias;
                            pos = afterSemi + 1;
                        }
                        unit.Enums.Add(en);
                        continue;
                    }

                    bool isFree = !compactHeader.Contains("::");
                    var parsedFn = TryParseMethodHeader(CppTypeMapper.NormalizeSpaces(header), string.Empty, "public", isFree);
                    if (parsedFn != null)
                    {
                        parsedFn.RawBody = body;
                        parsedFn.HasBody = true;
                        AttachHeaderMethodToUnit(parsedFn, unit);
                    }

                    pos = closeBrace + 1;
                }
                else
                {
                    string stmt = CppTypeMapper.NormalizeSpaces(header);
                    TryParseTopLevelDeclaration(stmt, unit);
                    pos = nextDelim + 1;
                }
            }
        }

        private static string StripDeclspecAndTemplate(string header, out string templateParams)
        {
            templateParams = string.Empty;
            string work = header ?? string.Empty;
            work = Regex.Replace(work, @"__declspec\s*\([^)]*\)", " ");
            work = Regex.Replace(work, @"__attribute__\s*\(\([^)]*\)\)", " ");
            work = Regex.Replace(work, @"\balignas\s*\([^)]*\)", " ");
            work = CppTypeMapper.NormalizeSpaces(work);

            if (work.StartsWith("template"))
            {
                int lt = work.IndexOf('<');
                if (lt > 0 && work.Substring(0, lt).Trim() == "template")
                {
                    int gt = CppTextUtils.FindMatchingDelimiter(work, lt, '<', '>');
                    if (gt > lt)
                    {
                        templateParams = work.Substring(lt + 1, gt - lt - 1).Trim();
                        work = work.Substring(gt + 1).Trim();
                    }
                }
            }

            // Strip C++11 "final" specifier before ":" or end of header so it isn't mistaken for the class name
            work = Regex.Replace(work, @"\s+final(?=\s*(?::|$))", "");
            return work;
        }

        private CppClassModel ParseClassOrStruct(Match classMatch, string templateParams, string body, string outerAccess)
        {
            bool isStruct = string.Equals(classMatch.Groups[1].Value, "struct", StringComparison.Ordinal);
            string name = classMatch.Groups[2].Value.Trim();
            string baseList = classMatch.Groups[3].Success ? classMatch.Groups[3].Value : string.Empty;
            return ParseClassOrStructParts(templateParams, isStruct, name, baseList, body, outerAccess);
        }

        private CppClassModel ParseClassOrStructParts(string templateParams, bool isStruct, string name, string baseList, string body, string outerAccess)
        {
            var cls = new CppClassModel();
            cls.TemplateParams = templateParams ?? string.Empty;
            cls.IsStruct = isStruct;
            cls.Name = name;
            cls.Access = outerAccess;

            if (!string.IsNullOrWhiteSpace(baseList))
            {
                var baseParts = CppTextUtils.SplitTopLevel(baseList, ',', true);
                foreach (var bp in baseParts)
                {
                    string cleanBase = Regex.Replace(bp.Trim(), @"^(?:public|protected|private|virtual)\s+", "").Trim();
                    cleanBase = Regex.Replace(cleanBase, @"^(?:public|protected|private|virtual)\s+", "").Trim();
                    if (!string.IsNullOrEmpty(cleanBase))
                        cls.BaseClasses.Add(cleanBase);
                }
            }

            ParseClassBody(body, cls);
            return cls;
        }

        private void ParseClassBody(string body, CppClassModel cls)
        {
            string currentAccess = cls.IsStruct ? "public" : "private";
            string cleanedBody = ExtractAtlColumnMap(body, cls);

            int pos = 0;
            int len = cleanedBody.Length;

            while (pos < len)
            {
                pos = SkipWhitespaceAndSemicolons(cleanedBody, pos);
                if (pos >= len) break;

                Match accMatch = Regex.Match(cleanedBody.Substring(pos), @"^(public|private|protected)\s*:");
                if (accMatch.Success)
                {
                    currentAccess = accMatch.Groups[1].Value;
                    pos += accMatch.Length;
                    continue;
                }

                Match macroSkip = Regex.Match(cleanedBody.Substring(pos), @"^(?:DECLARE_DYNAMIC|DECLARE_DYNCREATE|DECLARE_SERIAL|DECLARE_MESSAGE_MAP|Q_OBJECT)\s*(?:\([^)]*\))?\s*;?");
                if (macroSkip.Success)
                {
                    pos += macroSkip.Length;
                    continue;
                }

                int nextDelim = FindNextTopLevelStatementDelimiter(cleanedBody, pos);
                if (nextDelim < 0) break;

                string header = cleanedBody.Substring(pos, nextDelim - pos).Trim();
                char delim = cleanedBody[nextDelim];

                if (delim == '{')
                {
                    int closeBrace = CppTextUtils.FindMatchingDelimiter(cleanedBody, nextDelim, '{', '}');
                    if (closeBrace < 0) break;

                    string memberBody = cleanedBody.Substring(nextDelim + 1, closeBrace - nextDelim - 1);
                    string nestedTmpl;
                    string compactHeader = StripDeclspecAndTemplate(CppTypeMapper.NormalizeSpaces(header), out nestedTmpl);

                    Match nestedClsMatch = ClassStartRegex.Match(compactHeader);
                    if (nestedClsMatch.Success)
                    {
                        string nestedAccess = nestedClsMatch.Groups[1].Value == "struct" ? "public" : currentAccess;
                        var nested = ParseClassOrStruct(nestedClsMatch, nestedTmpl, memberBody, nestedAccess);
                        cls.NestedTypes.Add(nested);
                        pos = closeBrace + 1;

                        int afterSemi = cleanedBody.IndexOf(';', pos);
                        if (afterSemi > pos)
                        {
                            string trailing = cleanedBody.Substring(pos, afterSemi - pos).Trim();
                            if (!string.IsNullOrEmpty(trailing) && Regex.IsMatch(trailing, @"^[A-Za-z_*]"))
                            {
                                ParseFieldDeclaration(nested.Name + " " + trailing, currentAccess, cls);
                            }
                            pos = afterSemi + 1;
                        }
                        continue;
                    }

                    Match nestedEnumMatch = EnumStartRegex.Match(compactHeader);
                    if (nestedEnumMatch.Success)
                    {
                        var en = ParseEnum(nestedEnumMatch, memberBody, "public");
                        cls.NestedEnums.Add(en);
                        pos = closeBrace + 1;
                        pos = SkipWhitespaceAndSemicolons(cleanedBody, pos);
                        continue;
                    }

                    var method = TryParseMethodHeader(CppTypeMapper.NormalizeSpaces(header), cls.Name, currentAccess, false);
                    if (method != null)
                    {
                        method.RawBody = memberBody;
                        method.HasBody = true;
                        cls.Methods.Add(method);
                    }
                    else if (!compactHeader.Contains("("))
                    {
                        // Handle C++11 brace-initialized field "int m_val{0}" if any reached here
                        ParseFieldDeclaration(CppTypeMapper.NormalizeSpaces(header) + "{" + memberBody + "}", currentAccess, cls);
                        pos = closeBrace + 1;
                        pos = SkipWhitespaceAndSemicolons(cleanedBody, pos);
                        continue;
                    }

                    pos = closeBrace + 1;
                }
                else
                {
                    string stmt = CppTypeMapper.NormalizeSpaces(header);
                    if (stmt.StartsWith("friend ") || Regex.IsMatch(stmt, @"\bfriend\s+(?:class|struct)\b"))
                    {
                        cls.HasFriendDeclarations = true;
                    }
                    else if (!string.IsNullOrEmpty(stmt) && !stmt.StartsWith("using "))
                    {
                        if (LooksLikeMethodDeclaration(stmt))
                        {
                            var method = TryParseMethodHeader(stmt, cls.Name, currentAccess, false);
                            if (method != null)
                                cls.Methods.Add(method);
                        }
                        else
                        {
                            ParseFieldDeclaration(stmt, currentAccess, cls);
                        }
                    }
                    pos = nextDelim + 1;
                }
            }
        }

        private string ExtractAtlColumnMap(string body, CppClassModel cls)
        {
            Match beginMatch = ColumnMapBeginRegex.Match(body);
            if (!beginMatch.Success) return body;

            int endIdx = body.IndexOf("END_COLUMN_MAP", beginMatch.Index, StringComparison.Ordinal);
            if (endIdx < 0) return body;

            int closeParen = body.IndexOf(')', endIdx);
            if (closeParen < 0) closeParen = endIdx + "END_COLUMN_MAP".Length;

            string mapBlock = body.Substring(beginMatch.Index, closeParen - beginMatch.Index + 1);
            MatchCollection entries = ColumnEntryRegex.Matches(mapBlock);
            foreach (Match m in entries)
            {
                int ordinal;
                if (int.TryParse(m.Groups[1].Value, out ordinal))
                {
                    cls.ColumnMap.Add(new CppColumnMapEntry
                    {
                        Ordinal = ordinal,
                        FieldName = m.Groups[2].Value.Trim(),
                        MacroType = "COLUMN_ENTRY",
                        ExtraArgs = m.Groups[3].Success ? m.Groups[3].Value.Trim() : string.Empty
                    });
                }
            }

            return body.Remove(beginMatch.Index, closeParen - beginMatch.Index + 1);
        }

        private CppEnumModel ParseEnum(Match enumMatch, string body, string access)
        {
            var en = new CppEnumModel();
            en.IsEnumClass = enumMatch.Groups[1].Success;
            en.Name = enumMatch.Groups[2].Success && !string.IsNullOrWhiteSpace(enumMatch.Groups[2].Value)
                ? enumMatch.Groups[2].Value.Trim()
                : "AnonymousEnum";
            en.UnderlyingType = enumMatch.Groups[3].Success ? enumMatch.Groups[3].Value.Trim() : string.Empty;
            en.Access = access;

            var parts = CppTextUtils.SplitTopLevel(body, ',', false);
            foreach (var p in parts)
            {
                string item = p.Trim();
                if (string.IsNullOrEmpty(item)) continue;
                int eq = item.IndexOf('=');
                if (eq > 0)
                {
                    en.Members.Add(new CppEnumMember
                    {
                        Name = item.Substring(0, eq).Trim(),
                        Value = item.Substring(eq + 1).Trim()
                    });
                }
                else
                {
                    en.Members.Add(new CppEnumMember { Name = item, Value = string.Empty });
                }
            }
            return en;
        }

        private void TryParseTopLevelDeclaration(string stmt, CppSourceUnit unit)
        {
            if (string.IsNullOrWhiteSpace(stmt)) return;
            if (stmt.StartsWith("class ") || stmt.StartsWith("struct ") || stmt.StartsWith("using namespace"))
                return;

            if (stmt.StartsWith("typedef "))
            {
                string rest = stmt.Substring(8).Trim();
                // Function pointer typedef: typedef Ret (*Alias)(Args);
                Match fnPtrTd = Regex.Match(rest, @"^(.+?)\(\s*\*\s*([A-Za-z_]\w*)\s*\)\s*\(([^)]*)\)$");
                if (fnPtrTd.Success)
                {
                    unit.Typedefs.Add(new CppTypedefModel
                    {
                        Alias = fnPtrTd.Groups[2].Value.Trim(),
                        UnderlyingCppType = "std::function<" + fnPtrTd.Groups[1].Value.Trim() + "(" + fnPtrTd.Groups[3].Value.Trim() + ")>"
                    });
                    return;
                }

                int lastSpace = rest.LastIndexOf(' ');
                if (lastSpace > 0)
                {
                    string underlying = rest.Substring(0, lastSpace).Trim();
                    string alias = rest.Substring(lastSpace + 1).Trim().TrimEnd(';');
                    if (Regex.IsMatch(alias, @"^[A-Za-z_]\w*$"))
                    {
                        unit.Typedefs.Add(new CppTypedefModel
                        {
                            Alias = alias,
                            UnderlyingCppType = underlying
                        });
                    }
                }
                return;
            }

            Match usingAlias = Regex.Match(stmt, @"^using\s+([A-Za-z_]\w*)\s*=\s*(.+)$");
            if (usingAlias.Success)
            {
                unit.Typedefs.Add(new CppTypedefModel
                {
                    Alias = usingAlias.Groups[1].Value.Trim(),
                    UnderlyingCppType = usingAlias.Groups[2].Value.Trim()
                });
                return;
            }

            // DEFINE_GUID(Name, d1, d2, d3, b0..b7)
            Match defineGuid = Regex.Match(stmt, @"^DEFINE_GUID\s*\((.+)\)$");
            if (defineGuid.Success)
            {
                var parts = CppTextUtils.SplitTopLevel(defineGuid.Groups[1].Value, ',', false);
                if (parts.Count == 12)
                {
                    string guidName = parts[0].Trim();
                    string valExpr = "{" + parts[1].Trim() + "," + parts[2].Trim() + "," + parts[3].Trim()
                        + ",{" + parts[4].Trim() + "," + parts[5].Trim() + "," + parts[6].Trim() + "," + parts[7].Trim()
                        + "," + parts[8].Trim() + "," + parts[9].Trim() + "," + parts[10].Trim() + "," + parts[11].Trim() + "}}";
                    unit.GlobalConstants.Add(new CppConstantModel
                    {
                        CppType = "GUID",
                        Name = guidName,
                        ValueExpression = valExpr,
                        IsStatic = true
                    });
                }
                return;
            }

            string cleanStmt = Regex.Replace(stmt, @"__declspec\s*\([^)]*\)", " ");
            cleanStmt = Regex.Replace(cleanStmt, @"\b(?:EXTERN_C|extern\s+""C"")\b", " ");
            cleanStmt = CppTypeMapper.NormalizeSpaces(cleanStmt);

            Match constMatch = Regex.Match(cleanStmt, @"^(?:static\s+)?(?:extern\s+)?const(?:expr)?\s+(.+?)\s+([A-Za-z_]\w*)\s*=\s*(.+)$");
            if (constMatch.Success && !cleanStmt.Contains("("))
            {
                unit.GlobalConstants.Add(new CppConstantModel
                {
                    CppType = constMatch.Groups[1].Value.Trim(),
                    Name = constMatch.Groups[2].Value.Trim(),
                    ValueExpression = constMatch.Groups[3].Value.Trim(),
                    IsStatic = true
                });
                return;
            }

            // Free function prototype in header (preserves default parameter values)
            if (LooksLikeMethodDeclaration(cleanStmt))
            {
                var proto = TryParseMethodHeader(cleanStmt, string.Empty, "public", true);
                if (proto != null && !string.IsNullOrEmpty(proto.Name) && string.IsNullOrEmpty(proto.ClassName))
                {
                    proto.HasBody = false;
                    AttachFreeFunctionPrototypeOrImpl(proto, unit);
                }
            }
        }

        private bool LooksLikeMethodDeclaration(string stmt)
        {
            if (string.IsNullOrEmpty(stmt)) return false;
            // Function pointer field declaration like "void (*cb)(int)" is a field, not a method
            if (Regex.IsMatch(stmt, @"\(\s*\*\s*[A-Za-z_]\w*\s*\)")) return false;
            int openParen = stmt.IndexOf('(');
            int eqIdx = stmt.IndexOf('=');
            if (openParen < 0) return false;
            if (eqIdx >= 0 && eqIdx < openParen) return false;
            int closeParen = CppTextUtils.FindMatchingDelimiter(stmt, openParen, '(', ')');
            if (closeParen < 0) return false;
            string before = stmt.Substring(0, openParen).Trim();
            if (before.StartsWith("typedef ")) return false;
            return true;
        }
    }
}
