using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using CppToCSharpConverter.Models;

namespace CppToCSharpConverter.Core
{
    public class CppExpressionTranslator
    {
        private readonly CppTypeMapper _typeMapper;
        private readonly ProjectSymbolTable _symbols;
        private readonly ConversionOptions _options;

        public class LocalVarInfo
        {
            public string CSharpType;
            public bool IsCppPointer;
            public string PointedElementType;
            public bool IsString;
            public bool IsReferenceType;
            public bool IsFloat;
            public bool IsIterator;
        }

        private static readonly Dictionary<string, string> MathFuncMap = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            { "sin", "Math.Sin" }, { "sinf", "Math.Sin" },
            { "cos", "Math.Cos" }, { "cosf", "Math.Cos" },
            { "tan", "Math.Tan" }, { "tanf", "Math.Tan" },
            { "asin", "Math.Asin" }, { "asinf", "Math.Asin" },
            { "acos", "Math.Acos" }, { "acosf", "Math.Acos" },
            { "atan", "Math.Atan" }, { "atanf", "Math.Atan" },
            { "atan2", "Math.Atan2" }, { "atan2f", "Math.Atan2" },
            { "sinh", "Math.Sinh" }, { "cosh", "Math.Cosh" }, { "tanh", "Math.Tanh" },
            { "sqrt", "Math.Sqrt" }, { "sqrtf", "Math.Sqrt" },
            { "pow", "Math.Pow" }, { "powf", "Math.Pow" },
            { "exp", "Math.Exp" }, { "expf", "Math.Exp" },
            { "log", "Math.Log" }, { "logf", "Math.Log" },
            { "log10", "Math.Log10" }, { "log10f", "Math.Log10" },
            { "fabs", "Math.Abs" }, { "fabsf", "Math.Abs" }, { "abs", "Math.Abs" }, { "labs", "Math.Abs" },
            { "ceil", "Math.Ceiling" }, { "ceilf", "Math.Ceiling" },
            { "floor", "Math.Floor" }, { "floorf", "Math.Floor" },
            { "round", "Math.Round" }, { "roundf", "Math.Round" },
            { "fmod", "CppRuntime.FMod" }, { "fmodf", "CppRuntime.FMod" },
            { "isnan", "double.IsNaN" }, { "_isnan", "double.IsNaN" },
            { "isinf", "double.IsInfinity" },
            { "min", "Math.Min" }, { "max", "Math.Max" }
        };

        public CppExpressionTranslator(CppTypeMapper typeMapper, ProjectSymbolTable symbols, ConversionOptions options)
        {
            _typeMapper = typeMapper;
            _symbols = symbols;
            _options = options;
        }

        public List<string> TranslateMethodBody(string rawBody, CppClassModel currentClass, CppMethodModel currentMethod, out int todoCount)
        {
            List<HashSet<string>> perLineLocals;
            return TranslateMethodBody(rawBody, currentClass, currentMethod, out todoCount, out perLineLocals);
        }

        public List<string> TranslateMethodBody(string rawBody, CppClassModel currentClass, CppMethodModel currentMethod, out int todoCount, out List<HashSet<string>> perLineLocals)
        {
            todoCount = 0;
            var outputLines = new List<string>();
            perLineLocals = new List<HashSet<string>>();
            if (string.IsNullOrWhiteSpace(rawBody)) return outputLines;

            var scopeStack = new List<Dictionary<string, LocalVarInfo>>
            {
                new Dictionary<string, LocalVarInfo>(StringComparer.Ordinal)
            };
            var rootLocals = scopeStack[0];

            string retCs = currentMethod != null
                ? _typeMapper.MapType(currentMethod.ReturnCppType, false, true, currentClass).CSharpType
                : "void";
            bool isBoolMethod = (retCs == "bool");
            bool isIntMethod = (retCs == "int" || retCs == "long" || retCs == "short");

            if (currentMethod != null)
            {
                foreach (var p in currentMethod.Parameters)
                {
                    var mapped = _typeMapper.MapType(p.CppType, true, false, currentClass);
                    rootLocals[p.Name] = BuildVarInfo(mapped);
                }
            }

            if (currentClass != null)
            {
                RegisterClassFieldsIntoScope(currentClass, rootLocals);
            }

            // Track local variable declarations separately from fields/params so QualifyCrossFileSymbols
            // never rewrites a local variable into a global/macro from another module.
            var localScopeNames = new List<HashSet<string>>
            {
                new HashSet<string>(StringComparer.Ordinal)
            };

            HashSet<string> iteratedCharPointers = DetectIteratedCharPointers(rawBody);
            List<string> logicalItems = NormalizeBodyStatements(CppTextUtils.NormalizeLineEndings(rawBody));

            for (int i = 0; i < logicalItems.Count; i++)
            {
                string trimmed = logicalItems[i].Trim();

                if (string.IsNullOrEmpty(trimmed))
                {
                    if (outputLines.Count > 0 && !string.IsNullOrEmpty(outputLines[outputLines.Count - 1]))
                    {
                        outputLines.Add(string.Empty);
                        perLineLocals.Add(SnapshotNames(localScopeNames));
                    }
                    continue;
                }

                if (trimmed.StartsWith("/*") || trimmed.StartsWith("//"))
                {
                    outputLines.Add(trimmed);
                    perLineLocals.Add(SnapshotNames(localScopeNames));
                    continue;
                }

                string codePart;
                string trailingComment = CppTextUtils.ExtractTrailingLineComment(trimmed, out codePart);
                codePart = codePart.Trim();

                codePart = Regex.Replace(codePart, @"\s+;", ";");

                if (codePart == "};")
                    codePart = "}";
                else if (codePart.EndsWith("};") && !codePart.Contains("="))
                    codePart = codePart.Substring(0, codePart.Length - 1);

                var scopedView = new ScopedLocalsView(scopeStack, localScopeNames, iteratedCharPointers);
                int lineTodos = 0;
                string translated = TranslateStatementLine(codePart, currentClass, scopedView, isBoolMethod, isIntMethod, out lineTodos);
                todoCount += lineTodos;

                // Update block scope stack for braces in the translated code
                if (codePart == "}" || codePart.StartsWith("}"))
                {
                    if (scopeStack.Count > 1)
                    {
                        scopeStack.RemoveAt(scopeStack.Count - 1);
                        localScopeNames.RemoveAt(localScopeNames.Count - 1);
                    }
                }
                if (codePart == "{" || codePart.EndsWith("{"))
                {
                    scopeStack.Add(new Dictionary<string, LocalVarInfo>(StringComparer.Ordinal));
                    localScopeNames.Add(new HashSet<string>(StringComparer.Ordinal));
                }

                string finalLine = translated;
                if (!string.IsNullOrWhiteSpace(trailingComment) && _options.PreserveOriginalComments)
                {
                    string cleanComment = trailingComment.Trim();
                    if (cleanComment.Length > 2)
                        finalLine = string.IsNullOrEmpty(finalLine) ? cleanComment : (finalLine + " " + cleanComment);
                }

                if (!string.IsNullOrEmpty(finalLine))
                {
                    outputLines.Add(finalLine);
                    perLineLocals.Add(SnapshotNames(localScopeNames));
                }
            }

            while (outputLines.Count > 0 && string.IsNullOrEmpty(outputLines[outputLines.Count - 1]))
            {
                outputLines.RemoveAt(outputLines.Count - 1);
                perLineLocals.RemoveAt(perLineLocals.Count - 1);
            }

            FixSwitchFallthroughs(outputLines, perLineLocals);
            return outputLines;
        }

        private static HashSet<string> DetectIteratedCharPointers(string rawBody)
        {
            var set = new HashSet<string>(StringComparer.Ordinal);
            if (string.IsNullOrEmpty(rawBody)) return set;
            string stripped = CppTextUtils.StripComments(rawBody, true);
            foreach (Match m in Regex.Matches(stripped, @"\b([A-Za-z_]\w*)\s*(?:\+\+|--|\+=|-=)|(?:\+\+|--)\s*([A-Za-z_]\w*)"))
            {
                if (m.Groups[1].Success) set.Add(m.Groups[1].Value);
                if (m.Groups[2].Success) set.Add(m.Groups[2].Value);
            }
            foreach (Match m in Regex.Matches(stripped, @"(?<=^|[=,\(\[?:!&|+\-*/%<>]\s*|\breturn\s+)\*\s*([A-Za-z_]\w*)\b", RegexOptions.Multiline))
            {
                set.Add(m.Groups[1].Value);
            }
            return set;
        }

        private static void FixSwitchFallthroughs(List<string> lines, List<HashSet<string>> perLineLocals)
        {
            if (lines == null || lines.Count < 3) return;
            var switchDepths = new Stack<int>();
            int braceDepth = 0;
            bool pendingSwitch = false;
            bool inCaseBlock = false;
            bool caseHasCode = false;
            bool caseEndedWithJump = false;

            for (int i = 0; i < lines.Count; i++)
            {
                string codePart;
                CppTextUtils.ExtractTrailingLineComment(lines[i], out codePart);
                string t = codePart.Trim();
                if (string.IsNullOrEmpty(t)) continue;

                if (Regex.IsMatch(t, @"^switch\s*\("))
                {
                    if (t.EndsWith("{"))
                    {
                        switchDepths.Push(braceDepth);
                        braceDepth++;
                        pendingSwitch = false;
                        inCaseBlock = false;
                        caseHasCode = false;
                        caseEndedWithJump = false;
                    }
                    else
                    {
                        pendingSwitch = true;
                    }
                    continue;
                }

                if (switchDepths.Count > 0 && braceDepth == switchDepths.Peek() + 1)
                {
                    Match caseInline = Regex.Match(t, @"^(case\s+(?:[^:]|::)+:|default\s*:)(.*)$");
                    if (caseInline.Success)
                    {
                        if (inCaseBlock && caseHasCode && !caseEndedWithJump)
                        {
                            string lblHeader = caseInline.Groups[1].Value.Trim();
                            string targetLabel = lblHeader.StartsWith("default") ? "default" : lblHeader.Substring(0, lblHeader.Length - 1).Trim();
                            lines.Insert(i, "goto " + targetLabel + ";");
                            if (perLineLocals != null && i < perLineLocals.Count)
                                perLineLocals.Insert(i, new HashSet<string>(perLineLocals[i]));
                            i++;
                        }
                        inCaseBlock = true;
                        string inlineBody = StripStringLiterals(caseInline.Groups[2].Value.Trim());
                        caseHasCode = !string.IsNullOrEmpty(caseInline.Groups[2].Value.Trim());
                        caseEndedWithJump = caseHasCode && Regex.IsMatch(inlineBody, @"(?:^|[;\s])(?:break\s*;|return\b|throw\b|continue\s*;|goto\b)");
                    }
                    else if (t == "}" && inCaseBlock && caseHasCode && !caseEndedWithJump)
                    {
                        // C# does not allow falling out of the final switch section before '}'
                        lines.Insert(i, "break;");
                        if (perLineLocals != null && i < perLineLocals.Count)
                            perLineLocals.Insert(i, new HashSet<string>(perLineLocals[i]));
                        i++;
                        caseEndedWithJump = true;
                    }
                    else if (inCaseBlock && t != "{" && t != "}")
                    {
                        caseHasCode = true;
                        string codeOnlyT = StripStringLiterals(t);
                        caseEndedWithJump = Regex.IsMatch(codeOnlyT, @"^(?:break\s*;|return\b|throw\b|continue\s*;|goto\b)|(?:^|;)\s*break\s*;$");
                    }
                }

                string braceScan = StripStringLiterals(t);
                foreach (char c in braceScan)
                {
                    if (c == '{')
                    {
                        if (pendingSwitch)
                        {
                            switchDepths.Push(braceDepth);
                            pendingSwitch = false;
                            inCaseBlock = false;
                            caseHasCode = false;
                            caseEndedWithJump = false;
                        }
                        braceDepth++;
                    }
                    else if (c == '}')
                    {
                        braceDepth--;
                        if (switchDepths.Count > 0 && braceDepth == switchDepths.Peek())
                        {
                            switchDepths.Pop();
                            inCaseBlock = false;
                            caseHasCode = false;
                            caseEndedWithJump = false;
                        }
                    }
                }
            }
        }

        private static string StripStringLiterals(string text)
        {
            if (string.IsNullOrEmpty(text) || (!text.Contains("\"") && !text.Contains("'"))) return text;
            var sb = new StringBuilder(text.Length);
            bool inStr = false, inChar = false;
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (inStr) { if (c == '\\') i++; else if (c == '"') inStr = false; sb.Append(' '); continue; }
                if (inChar) { if (c == '\\') i++; else if (c == '\'') inChar = false; sb.Append(' '); continue; }
                if (c == '"') { inStr = true; sb.Append(' '); continue; }
                if (c == '\'') { inChar = true; sb.Append(' '); continue; }
                sb.Append(c);
            }
            return sb.ToString();
        }

        private static HashSet<string> SnapshotNames(List<HashSet<string>> scopes)
        {
            var set = new HashSet<string>(StringComparer.Ordinal);
            foreach (var s in scopes)
            {
                foreach (var n in s) set.Add(n);
            }
            return set;
        }

        private static bool IsHexDigitChar(char c)
        {
            return (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F');
        }

        private class ScopedLocalsView
        {
            private readonly List<Dictionary<string, LocalVarInfo>> _stack;
            private readonly List<HashSet<string>> _localNames;
            public readonly HashSet<string> IteratedCharPointers;

            public ScopedLocalsView(List<Dictionary<string, LocalVarInfo>> stack, List<HashSet<string>> localNames, HashSet<string> iteratedCharPointers = null)
            {
                _stack = stack;
                _localNames = localNames;
                IteratedCharPointers = iteratedCharPointers ?? new HashSet<string>(StringComparer.Ordinal);
            }

            public ScopedLocalsView(Dictionary<string, LocalVarInfo> singleScope)
            {
                _stack = new List<Dictionary<string, LocalVarInfo>>();
                if (singleScope != null) _stack.Add(singleScope);
                _localNames = new List<HashSet<string>> { new HashSet<string>(StringComparer.Ordinal) };
                IteratedCharPointers = new HashSet<string>(StringComparer.Ordinal);
            }

            public bool TryGetValue(string name, out LocalVarInfo info)
            {
                for (int i = _stack.Count - 1; i >= 0; i--)
                {
                    if (_stack[i].TryGetValue(name, out info))
                        return true;
                }
                info = null;
                return false;
            }

            public void SetLocal(string name, LocalVarInfo info)
            {
                if (string.IsNullOrEmpty(name) || _stack.Count == 0) return;
                _stack[_stack.Count - 1][name] = info;
                _localNames[_localNames.Count - 1].Add(name);
            }
        }

        private static List<string> NormalizeBodyStatements(string normalizedBody)
        {
            var items = new List<string>();
            if (string.IsNullOrEmpty(normalizedBody)) return items;

            string[] rawLines = normalizedBody.Split('\n');
            var pending = new StringBuilder();
            bool inBlockComment = false;
            int paren = 0;
            int bracket = 0;
            int braceInitDepth = 0;

            Action flushPending = () =>
            {
                if (pending.Length > 0)
                {
                    string s = pending.ToString().Trim();
                    pending.Clear();
                    if (!string.IsNullOrEmpty(s))
                        items.Add(s);
                }
            };

            for (int lineIdx = 0; lineIdx < rawLines.Length; lineIdx++)
            {
                string rawLine = rawLines[lineIdx];
                string trimmed = rawLine.Trim();

                if (inBlockComment)
                {
                    items.Add(trimmed);
                    if (trimmed.Contains("*/")) inBlockComment = false;
                    continue;
                }

                if (string.IsNullOrEmpty(trimmed))
                {
                    if (pending.Length == 0) items.Add(string.Empty);
                    continue;
                }

                if (trimmed.StartsWith("/*"))
                {
                    if (pending.Length == 0)
                    {
                        items.Add(trimmed);
                        if (!trimmed.Contains("*/")) inBlockComment = true;
                        continue;
                    }
                }

                if (trimmed.StartsWith("//") || trimmed.StartsWith("#"))
                {
                    if (pending.Length == 0)
                    {
                        items.Add(trimmed);
                        continue;
                    }
                }

                string codePart;
                string trailingComment = CppTextUtils.ExtractTrailingLineComment(trimmed, out codePart);
                codePart = codePart.Trim();

                if (string.IsNullOrEmpty(codePart))
                {
                    if (pending.Length == 0 && !string.IsNullOrEmpty(trailingComment))
                        items.Add(trailingComment.Trim());
                    continue;
                }

                bool inStr = false;
                bool inChar = false;
                bool inLineBlock = false;
                for (int i = 0; i < codePart.Length; i++)
                {
                    char c = codePart[i];
                    char next = (i + 1 < codePart.Length) ? codePart[i + 1] : '\0';

                    if (inLineBlock)
                    {
                        pending.Append(c);
                        if (c == '*' && next == '/') { pending.Append(next); i++; inLineBlock = false; }
                        continue;
                    }
                    if (inStr)
                    {
                        pending.Append(c);
                        if (c == '\\' && i + 1 < codePart.Length) pending.Append(codePart[++i]);
                        else if (c == '"') inStr = false;
                        continue;
                    }
                    if (inChar)
                    {
                        pending.Append(c);
                        if (c == '\\' && i + 1 < codePart.Length) pending.Append(codePart[++i]);
                        else if (c == '\'') inChar = false;
                        continue;
                    }

                    if (c == '/' && next == '*') { inLineBlock = true; pending.Append(c); pending.Append(next); i++; continue; }
                    if (c == '"') { inStr = true; pending.Append(c); continue; }
                    if (c == '\'')
                    {
                        bool isDigitSep = i > 0 && i + 1 < codePart.Length && IsHexDigitChar(codePart[i - 1]) && IsHexDigitChar(codePart[i + 1]);
                        if (!isDigitSep) inChar = true;
                        pending.Append(c);
                        continue;
                    }

                    if (c == '(') paren++;
                    else if (c == ')' && paren > 0) paren--;
                    else if (c == '[') bracket++;
                    else if (c == ']' && bracket > 0) bracket--;

                    if (paren == 0 && bracket == 0)
                    {
                        if (c == '{')
                        {
                            string cur = pending.ToString().Trim();
                            if (cur.EndsWith("=") || cur.EndsWith("return") || cur.EndsWith("(") || cur.EndsWith(",") || braceInitDepth > 0)
                            {
                                braceInitDepth++;
                                pending.Append(c);
                            }
                            else
                            {
                                pending.Append(c);
                                string flushed = pending.ToString().Trim();
                                pending.Clear();
                                if (i == codePart.Length - 1 && !string.IsNullOrEmpty(trailingComment))
                                    flushed += " " + trailingComment.Trim();
                                items.Add(flushed);
                            }
                            continue;
                        }
                        if (c == '}')
                        {
                            if (braceInitDepth > 0)
                            {
                                braceInitDepth--;
                                pending.Append(c);
                                continue;
                            }
                            flushPending();
                            string closeStr = "}";
                            if (next == ';')
                            {
                                closeStr = "};";
                                i++;
                            }
                            if (i == codePart.Length - 1 && !string.IsNullOrEmpty(trailingComment))
                                closeStr += " " + trailingComment.Trim();
                            items.Add(closeStr);
                            continue;
                        }
                        if (c == ';')
                        {
                            pending.Append(c);
                            string flushed = pending.ToString().Trim();
                            pending.Clear();
                            if (i == codePart.Length - 1 && !string.IsNullOrEmpty(trailingComment))
                                flushed += " " + trailingComment.Trim();
                            items.Add(flushed);
                            continue;
                        }
                    }

                    pending.Append(c);
                }

            // End of physical line: decide whether to flush or keep accumulating across line break
                if (pending.Length > 0)
                {
                    string pendingTrim = pending.ToString().Trim();
                    bool keepOpen = paren > 0 || bracket > 0 || braceInitDepth > 0
                        || EndsWithContinuationToken(pendingTrim)
                        || StartsWithStreamOutput(pendingTrim)
                        || NextNonEmptyLineStartsWithContinuation(rawLines, lineIdx + 1);
                    if (!keepOpen)
                    {
                        string flushed = pendingTrim;
                        pending.Clear();
                        if (!string.IsNullOrEmpty(trailingComment))
                            flushed += " " + trailingComment.Trim();
                        items.Add(flushed);
                    }
                    else
                    {
                        pending.Append(' ');
                    }
                }
            }

            flushPending();
            return items;
        }

        private static bool StartsWithStreamOutput(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            return Regex.IsMatch(text, @"(?:^|\)\s*)(?:std::)?(?:cout|cerr)\s*<<");
        }

        private static bool NextNonEmptyLineStartsWithContinuation(string[] rawLines, int startIdx)
        {
            for (int j = startIdx; j < rawLines.Length; j++)
            {
                string t = rawLines[j].Trim();
                if (string.IsNullOrEmpty(t) || t.StartsWith("//") || t.StartsWith("/*")) continue;
                return t.StartsWith("<<") || t.StartsWith(">>") || t.StartsWith("&&") || t.StartsWith("||")
                    || t.StartsWith("->") || t.StartsWith(".") || t.StartsWith("?") || t.StartsWith(":")
                    || t.StartsWith("==") || t.StartsWith("!=") || t.StartsWith("<=") || t.StartsWith(">=");
            }
            return false;
        }

        private static bool EndsWithContinuationToken(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            // Control flow headers (if (...) / else / for (...) / while (...) / switch (...) / try / catch (...) / case X:) end cleanly at newline
            if (Regex.IsMatch(text, @"^(?:if|else\s+if|while|for|switch|catch)\s*\([\s\S]*\)$")
                || text == "else" || text == "do" || text == "try"
                || Regex.IsMatch(text, @"^(?:case\s+.+|default)\s*:$"))
            {
                return false;
            }
            char last = text[text.Length - 1];
            return last == ',' || last == '=' || last == '+' || last == '-' || last == '*' || last == '/'
                || last == '?' || last == ':' || last == '.' || last == '&' || last == '|' || last == '<' || last == '>';
        }

        private void RegisterClassFieldsIntoScope(CppClassModel cls, Dictionary<string, LocalVarInfo> locals)
        {
            var visited = new HashSet<string>(StringComparer.Ordinal);
            var queue = new Queue<CppClassModel>();
            queue.Enqueue(cls);

            while (queue.Count > 0)
            {
                var cur = queue.Dequeue();
                if (cur == null || !visited.Add(cur.Name)) continue;

                foreach (var f in cur.Fields)
                {
                    if (string.IsNullOrEmpty(f.Name) || locals.ContainsKey(f.Name)) continue;
                    string cleanBase = Regex.Replace(f.CppType ?? string.Empty, @"\bconst\b", "").Trim();
                    if (f.ArrayDimensions.Count == 1 && (cleanBase == "char" || cleanBase == "wchar_t" || cleanBase == "TCHAR"))
                    {
                        locals[f.Name] = new LocalVarInfo { CSharpType = "string", IsString = true, IsReferenceType = true };
                        continue;
                    }
                    if (f.IsPointer && f.IsAllocatedAsArray)
                    {
                        string elemRaw = f.CppType.TrimEnd('*').Trim();
                        string elemCs = _typeMapper.MapType(elemRaw, false, false, cur).CSharpType;
                        locals[f.Name] = new LocalVarInfo { CSharpType = elemCs + "[]", IsReferenceType = true };
                        continue;
                    }
                    var mapped = _typeMapper.MapType(f.CppType, false, false, cur);
                    locals[f.Name] = BuildVarInfo(mapped);
                }

                foreach (var b in cur.BaseClasses)
                {
                    string cleanBase = b.Replace("::", ".");
                    int lt = cleanBase.IndexOf('<');
                    if (lt > 0) cleanBase = cleanBase.Substring(0, lt).Trim();
                    CppClassModel baseCls;
                    if (_symbols.Classes.TryGetValue(cleanBase, out baseCls))
                        queue.Enqueue(baseCls);
                }
            }
        }

        private LocalVarInfo BuildVarInfo(MappedTypeInfo mapped)
        {
            bool isValue = mapped.IsCppPointer
                || CppTypeMapper.IsPrimitiveOrValueType(mapped.CSharpType)
                || mapped.CSharpType == "IntPtr"
                || mapped.CSharpType == "UIntPtr"
                || _symbols.EnumNames.Contains(mapped.CSharpType);

            return new LocalVarInfo
            {
                CSharpType = mapped.CSharpType,
                IsCppPointer = mapped.IsCppPointer,
                PointedElementType = mapped.PointedElementType,
                IsString = mapped.IsString,
                IsReferenceType = !isValue && mapped.CSharpType != "void" && mapped.CSharpType != "var",
                IsFloat = (mapped.CSharpType == "float")
            };
        }

        private string TranslateStatementLine(string code, CppClassModel currentClass, ScopedLocalsView locals, bool isBoolMethod, bool isIntMethod, out int todoCount)
        {
            todoCount = 0;
            if (string.IsNullOrWhiteSpace(code)) return string.Empty;
            if (code == "{" || code == "}") return code;

            string line = code;

            // Strip elaborated C/C++ type specifiers (struct/class/enum/union) on local declarations
            line = Regex.Replace(line, @"^((?:(?:const|static|constexpr|volatile)\s+)*)(?:struct|class|enum|union)\s+([A-Za-z_]\w*(?:\s*<[^;{}()=]*>)?(?:\s*[*&]+|\s+[A-Za-z_]))", "$1$2");

            // Normalize alignment spaces before '.' or '->' (e.g. "command  .Format(" -> "command.Format(")
            line = CppTextUtils.ReplaceOutsideStringsAndComments(line, @"(?<=[A-Za-z0-9_)\]])\s+(\.|->)\s*(?=[A-Za-z_])", m => m.Groups[1].Value);

            // Handle single-line control statements like "if (p) delete p;" or "else return 1;"
            string inlineCtrl = TryTranslateInlineControlStatement(line, currentClass, locals, isBoolMethod, isIntMethod, ref todoCount);
            if (inlineCtrl != null)
                return inlineCtrl;

            if (Regex.IsMatch(line, @"^(?:AFX_MANAGE_STATE\s*\(.*\)|USES_CONVERSION)\s*;$"))
            {
                return "// " + line;
            }

            if (isBoolMethod)
            {
                if (Regex.IsMatch(line, @"^return\s+0\s*;$")) return "return false;";
                if (Regex.IsMatch(line, @"^return\s+1\s*;$")) return "return true;";
            }

            if (isIntMethod)
            {
                if (Regex.IsMatch(line, @"^return\s+(?:true|TRUE)\s*;$")) return "return 1;";
                if (Regex.IsMatch(line, @"^return\s+(?:false|FALSE)\s*;$")) return "return 0;";
            }

            if (isIntMethod && line.StartsWith("return ") && line.EndsWith(";"))
            {
                string retExprRaw = line.Substring(7, line.Length - 8).Trim();
                string retExprCs = TranslateExpressionCore(retExprRaw, currentClass, locals, ref todoCount);
                if (!retExprRaw.Contains("?") && LooksLikeBooleanComparison(retExprCs))
                    return "return (" + retExprCs + ") ? 1 : 0;";
                LocalVarInfo retVarInfo = null;
                if (locals != null && locals.TryGetValue(retExprCs, out retVarInfo) && retVarInfo.CSharpType == "bool")
                    return "return (" + retExprCs + " ? 1 : 0);";
                if (retExprRaw.Contains("?"))
                {
                    retExprCs = Regex.Replace(retExprCs, @"(?<=[?:]\s*)(?:true|TRUE)\b", "1");
                    retExprCs = Regex.Replace(retExprCs, @"(?<=[?:]\s*)(?:false|FALSE)\b", "0");
                }
                retExprCs = CastUnscopedEnumIfNeeded(retExprCs, "int");
                return "return " + retExprCs + ";";
            }

            Match dupenv = Regex.Match(line, @"^_dupenv_s\s*\(\s*&\s*([A-Za-z_]\w*)\s*,\s*[^,]+,\s*(.+)\)\s*;$");
            if (dupenv.Success)
            {
                string target = dupenv.Groups[1].Value.Trim();
                string envName = TranslateExpressionCore(dupenv.Groups[2].Value.Trim(), currentClass, locals, ref todoCount);
                return target + " = Environment.GetEnvironmentVariable(" + envName + ");";
            }

            Match cstrFormat = Regex.Match(line, @"^((?:else\s+)?)([A-Za-z_]\w*(?:(?:\.|->)[A-Za-z_]\w*)*)\.Format\s*\((.*)$");
            if (cstrFormat.Success)
            {
                string prefix = cstrFormat.Groups[1].Value;
                string target = TranslateExpressionCore(cstrFormat.Groups[2].Value.Trim(), currentClass, locals, ref todoCount);
                string rest = TranslateExpressionCore(cstrFormat.Groups[3].Value, currentClass, locals, ref todoCount);
                return prefix + target + " = CppRuntime.SPrintf(" + rest;
            }


            Match delArr = Regex.Match(line, @"^delete\s*\[\s*\]\s*([^;]+)\s*;$");
            if (delArr.Success)
            {
                string target = TranslateExpressionCore(delArr.Groups[1].Value.Trim(), currentClass, locals, ref todoCount);
                return target + " = null;";
            }

            Match delPtr = Regex.Match(line, @"^delete\s+([^;]+)\s*;$");
            if (delPtr.Success)
            {
                string rawTarget = delPtr.Groups[1].Value.Trim();
                string target = TranslateExpressionCore(rawTarget, currentClass, locals, ref todoCount);
                LocalVarInfo ptrInfo = null;
                if (locals != null && locals.TryGetValue(rawTarget, out ptrInfo) && ptrInfo.IsCppPointer)
                    return target + " = default(" + ptrInfo.CSharpType + ");";
                return "CppRuntime.DisposeIfNeeded(ref " + target + ");";
            }

            Match freePtr = Regex.Match(line, @"^free\s*\(\s*([^)]+)\s*\)\s*;$");
            if (freePtr.Success)
            {
                string target = TranslateExpressionCore(freePtr.Groups[1].Value.Trim(), currentClass, locals, ref todoCount);
                return target + " = null;";
            }

            // CString::clear() / Empty() -> s = string.Empty;
            Match strClear = Regex.Match(line, @"^([A-Za-z_]\w*(?:(?:\.|->)[A-Za-z_]\w*)*)\s*\.\s*(?:clear|Empty)\s*\(\s*\)\s*;$");
            if (strClear.Success)
            {
                string rawObj = strClear.Groups[1].Value.Trim();
                if (IsKnownStringVar(rawObj, locals))
                {
                    return TranslateExpressionCore(rawObj, currentClass, locals, ref todoCount) + " = string.Empty;";
                }
            }

            // CString::Replace / MakeUpper / MakeLower / Trim* mutate in-place in C++ but return new strings in C#
            Match strReplace = Regex.Match(line, @"^([A-Za-z_]\w*(?:(?:\.|->)[A-Za-z_]\w*)*)\s*\.\s*(Replace|MakeUpper|MakeLower|Trim|TrimRight|TrimLeft)\s*\((.*)\)\s*;$");
            if (strReplace.Success)
            {
                string rawObj = strReplace.Groups[1].Value.Trim();
                if (IsKnownStringVar(rawObj, locals))
                {
                    string objCs = TranslateExpressionCore(rawObj, currentClass, locals, ref todoCount);
                    string method = strReplace.Groups[2].Value;
                    string argsCs = TranslateExpressionCore(strReplace.Groups[3].Value.Trim(), currentClass, locals, ref todoCount);
                    if (method == "Replace")
                        return objCs + " = " + objCs + ".Replace(" + argsCs + ");";
                    if (method == "MakeUpper")
                        return objCs + " = " + objCs + ".ToUpper();";
                    if (method == "MakeLower")
                        return objCs + " = " + objCs + ".ToLower();";
                    if (method == "Trim")
                        return objCs + " = " + objCs + ".Trim();";
                    if (method == "TrimRight")
                        return objCs + " = " + objCs + ".TrimEnd(" + (string.IsNullOrWhiteSpace(argsCs) ? "" : argsCs) + ");";
                    if (method == "TrimLeft")
                        return objCs + " = " + objCs + ".TrimStart(" + (string.IsNullOrWhiteSpace(argsCs) ? "" : argsCs) + ");";
                }
            }

            if (Regex.IsMatch(line, @"^(?:std::)?(cout|cerr)\s*<<"))
            {
                return TranslateStreamOutputCore(line, currentClass, locals, ref todoCount);
            }

            // Iterator loop: for (auto it = col.begin(); it != col.end(); ++it) -> foreach (var it in col)
            Match iterFor = Regex.Match(line, @"^for\s*\(\s*(?:const\s+)?(?:auto|[A-Za-z_][\w:<>*&\s]*?(?:const_)?iterator)\s+([A-Za-z_]\w*)\s*=\s*([A-Za-z_]\w*(?:(?:\.|->)[A-Za-z_]\w*)*)\.c?begin\s*\(\s*\)\s*;\s*[A-Za-z_]\w*\s*!=\s*[A-Za-z_]\w*(?:(?:\.|->)[A-Za-z_]\w*)*\.c?end\s*\(\s*\)\s*;\s*(?:\+\+[A-Za-z_]\w*|[A-Za-z_]\w*\+\+)\s*\)\s*(\{?)$");
            if (iterFor.Success)
            {
                string itName = CppTextUtils.SanitizeIdentifier(iterFor.Groups[1].Value.Trim());
                string colCs = TranslateExpressionCore(iterFor.Groups[2].Value.Trim(), currentClass, locals, ref todoCount);
                locals.SetLocal(itName, new LocalVarInfo { CSharpType = "var", IsIterator = true });
                return "foreach (var " + itName + " in " + colCs + ")" + (string.IsNullOrEmpty(iterFor.Groups[3].Value) ? "" : " {");
            }

            // vec.pop_back(); -> if (vec.Count > 0) vec.RemoveAt(vec.Count - 1);
            Match popBack = Regex.Match(line, @"^([A-Za-z_]\w*(?:(?:\.|->)[A-Za-z_]\w*)*)\.pop_back\s*\(\s*\)\s*;$");
            if (popBack.Success)
            {
                string colCs = TranslateExpressionCore(popBack.Groups[1].Value.Trim(), currentClass, locals, ref todoCount);
                return "if (" + colCs + ".Count > 0) " + colCs + ".RemoveAt(" + colCs + ".Count - 1);";
            }

            if (Regex.IsMatch(line, @"^[A-Za-z_]\w*(?:(?:\.|->)[A-Za-z_]\w*)*\.reserve\s*\(.*\)\s*;$"))
            {
                return "// " + line;
            }

            // Pointer dereference assignment: *p = expr; -> p.Value = expr;
            Match derefAssign = Regex.Match(line, @"^\*\s*([A-Za-z_]\w*)\s*=\s*([^;]+)\s*;$");
            if (derefAssign.Success)
            {
                string ptrName = derefAssign.Groups[1].Value.Trim();
                LocalVarInfo ptrInfo;
                if (locals != null && locals.TryGetValue(ptrName, out ptrInfo) && ptrInfo.IsCppPointer)
                {
                    string rhsCs = TranslateExpressionCore(derefAssign.Groups[2].Value.Trim(), currentClass, locals, ref todoCount);
                    if (ptrInfo.PointedElementType == "char" && rhsCs == "0") rhsCs = "'\\0'";
                    return ptrName + ".Value = " + rhsCs + ";";
                }
            }

            Match rangeFor = Regex.Match(line, @"^for\s*\(\s*(?:const\s+)?([A-Za-z_][\w:<>*&\s]*?)\s*(?:[&*]\s*)*([A-Za-z_]\w*)\s*:\s*(.+)\)\s*(\{?)$");
            if (rangeFor.Success && !rangeFor.Groups[3].Value.Contains(";"))
            {
                string itemTypeRaw = rangeFor.Groups[1].Value.Trim();
                string itemName = CppTextUtils.SanitizeIdentifier(rangeFor.Groups[2].Value.Trim());
                string colExpr = TranslateExpressionCore(rangeFor.Groups[3].Value.Trim(), currentClass, locals, ref todoCount);
                string mappedType = itemTypeRaw == "auto" || itemTypeRaw == "auto&" || itemTypeRaw == "const auto&"
                    ? "var"
                    : _typeMapper.MapType(itemTypeRaw, false, false, currentClass).CSharpType;
                if (mappedType != "var")
                    locals.SetLocal(itemName, BuildVarInfo(_typeMapper.MapType(itemTypeRaw, false, false, currentClass)));
                else
                    locals.SetLocal(itemName, new LocalVarInfo { CSharpType = "var" });
                return "foreach (" + mappedType + " " + itemName + " in " + colExpr + ")" + (string.IsNullOrEmpty(rangeFor.Groups[4].Value) ? "" : " {");
            }

            if (Regex.IsMatch(line, @"^catch\s*\(\s*\.\.\.\s*\)"))
            {
                return Regex.Replace(line, @"catch\s*\(\s*\.\.\.\s*\)", "catch (Exception)");
            }
            Match catchPrim = Regex.Match(line, @"^catch\s*\(\s*(?:const\s+)?(?:char\s*\*|int|long|string)\s*([A-Za-z_]\w*)?\s*\)");
            if (catchPrim.Success)
            {
                string exName = catchPrim.Groups[1].Success ? (" " + catchPrim.Groups[1].Value) : "";
                return "catch (Exception" + exName + ")" + line.Substring(catchPrim.Length);
            }

            string strFuncConverted = TryTranslateCStringStatement(line, currentClass, locals, ref todoCount);
            if (strFuncConverted != null)
                return strFuncConverted;

            string strCharWrite = TryTranslateStringCharAssignment(line, currentClass, locals, ref todoCount);
            if (strCharWrite != null)
                return strCharWrite;

            // Multi-variable local declaration: CString a, b, c; or int x = 0, y = 1;
            if (line.EndsWith(";") && line.Contains(","))
            {
                string multiConverted = TryTranslateMultiVarDeclaration(line, currentClass, locals, ref todoCount);
                if (multiConverted != null)
                    return multiConverted;
            }

            Match ptrAddrMatch = Regex.Match(line, @"^(?:(?:static|const)\s+)*([A-Za-z_][\w:<>]*)\s*\*\s*([A-Za-z_]\w*)\s*=\s*&\s*([A-Za-z_]\w*(?:\.[A-Za-z_]\w*)*)\s*\[\s*([^\]]+)\s*\]\s*;$");
            if (ptrAddrMatch.Success)
            {
                string rawElemType = ptrAddrMatch.Groups[1].Value.Trim();
                string varName = CppTextUtils.SanitizeIdentifier(ptrAddrMatch.Groups[2].Value.Trim());
                string arrName = ptrAddrMatch.Groups[3].Value.Trim();
                string idxExpr = TranslateExpressionCore(ptrAddrMatch.Groups[4].Value.Trim(), currentClass, locals, ref todoCount);

                if (rawElemType == "char" || rawElemType == "wchar_t" || rawElemType == "TCHAR")
                {
                    locals.SetLocal(varName, new LocalVarInfo { CSharpType = "string", IsString = true, IsReferenceType = true });
                    return "string " + varName + " = " + arrName + ";";
                }

                string elemCsType = _typeMapper.MapType(rawElemType, false, false, currentClass).CSharpType;
                locals.SetLocal(varName, new LocalVarInfo
                {
                    CSharpType = "CppPointer<" + elemCsType + ">",
                    IsCppPointer = true,
                    PointedElementType = elemCsType
                });
                return "CppPointer<" + elemCsType + "> " + varName + " = new CppPointer<" + elemCsType + ">(" + arrName + ", " + idxExpr + ");";
            }

            Match ptrSingleAddr = Regex.Match(line, @"^(?:(?:static|const)\s+)*([A-Za-z_][\w:<>]*)\s*\*\s*([A-Za-z_]\w*)\s*=\s*&\s*([A-Za-z_]\w*(?:\.[A-Za-z_]\w*)*)\s*;$");
            if (ptrSingleAddr.Success && !IsControlKeyword(ptrSingleAddr.Groups[1].Value))
            {
                string rawType = ptrSingleAddr.Groups[1].Value.Trim();
                string varName = CppTextUtils.SanitizeIdentifier(ptrSingleAddr.Groups[2].Value.Trim());
                string targetVar = ptrSingleAddr.Groups[3].Value.Trim();
                var mapped = _typeMapper.MapType(rawType + "*", false, false, currentClass);

                locals.SetLocal(varName, BuildVarInfo(mapped));

                if (mapped.IsCppPointer)
                    return mapped.CSharpType + " " + varName + " = " + mapped.CSharpType + ".FromObject(" + targetVar + ");";
                return mapped.CSharpType + " " + varName + " = " + targetVar + ";";
            }

            Match ptrCastMatch = Regex.Match(line, @"^(?:(?:static|const)\s+)*([A-Za-z_][\w:<>]*)\s*\*\s*([A-Za-z_]\w*)\s*=\s*\(\s*(?:const\s+)?([A-Za-z_][\w:<>]*)\s*\*\s*\)\s*(.+);$");
            if (ptrCastMatch.Success)
            {
                string rawElemType = ptrCastMatch.Groups[1].Value.Trim();
                string varName = CppTextUtils.SanitizeIdentifier(ptrCastMatch.Groups[2].Value.Trim());
                string rhsRaw = ptrCastMatch.Groups[4].Value.Trim();
                string rhs = TranslateExpressionCore(rhsRaw, currentClass, locals, ref todoCount);

                if (rawElemType == "char" || rawElemType == "wchar_t" || rawElemType == "TCHAR")
                {
                    locals.SetLocal(varName, new LocalVarInfo { CSharpType = "string", IsString = true, IsReferenceType = true });
                    return "string " + varName + " = Convert.ToString(" + rhs + ");";
                }
                if (rawElemType == "void")
                {
                    locals.SetLocal(varName, new LocalVarInfo { CSharpType = "object", IsReferenceType = true });
                    return "object " + varName + " = " + rhs + ";";
                }

                string elemCsType = _typeMapper.MapType(rawElemType, false, false, currentClass).CSharpType;
                locals.SetLocal(varName, new LocalVarInfo
                {
                    CSharpType = "CppPointer<" + elemCsType + ">",
                    IsCppPointer = true,
                    PointedElementType = elemCsType
                });
                return "CppPointer<" + elemCsType + "> " + varName + " = CppPointer<" + elemCsType + ">.FromObject(" + rhs + ");";
            }

            Match ptrArrMatch = Regex.Match(line, @"^(?:(?:static|const)\s+)*([A-Za-z_][\w:<>]*)\s*\*\s*([A-Za-z_]\w*)\s*\[\s*([^\]]+)\s*\]\s*;$");
            if (ptrArrMatch.Success && !IsControlKeyword(ptrArrMatch.Groups[1].Value))
            {
                string rawElem = ptrArrMatch.Groups[1].Value.Trim();
                string varName = CppTextUtils.SanitizeIdentifier(ptrArrMatch.Groups[2].Value.Trim());
                string dimExpr = TranslateExpressionCore(ptrArrMatch.Groups[3].Value.Trim(), currentClass, locals, ref todoCount);
                string elemCs = (rawElem == "char" || rawElem == "wchar_t" || rawElem == "TCHAR")
                    ? "string"
                    : _typeMapper.MapType(rawElem + "*", false, false, currentClass).CSharpType;
                locals.SetLocal(varName, new LocalVarInfo { CSharpType = elemCs + "[]", IsReferenceType = true });
                return elemCs + "[] " + varName + " = new " + elemCs + "[" + dimExpr + "];";
            }

            Match ptrCastAssign = Regex.Match(line, @"^([A-Za-z_]\w*(?:(?:\.|->)[A-Za-z_]\w*)*)\s*=\s*\(\s*(?:const\s+)?([A-Za-z_][\w:<>]*)\s*\*\s*\)\s*(.+);$");
            if (ptrCastAssign.Success)
            {
                string rawLhs = ptrCastAssign.Groups[1].Value.Trim();
                string rawCastType = ptrCastAssign.Groups[2].Value.Trim();
                string rhs = TranslateExpressionCore(ptrCastAssign.Groups[3].Value.Trim(), currentClass, locals, ref todoCount);
                string lhs = TranslateExpressionCore(rawLhs, currentClass, locals, ref todoCount);

                if (rawCastType == "char" || rawCastType == "wchar_t" || rawCastType == "TCHAR")
                    return lhs + " = Convert.ToString(" + rhs + ");";
                if (rawCastType == "void")
                    return lhs + " = (object)(" + rhs + ");";

                string elemCs = _typeMapper.MapType(rawCastType, false, false, currentClass).CSharpType;
                LocalVarInfo lhsInfo;
                bool lhsIsCppPtr = (locals != null && locals.TryGetValue(rawLhs, out lhsInfo) && lhsInfo.IsCppPointer);
                if (lhsIsCppPtr || _symbols.IsKnownStruct(elemCs, currentClass))
                    return lhs + " = CppPointer<" + elemCs + ">.FromObject(" + rhs + ");";

                return lhs + " = (" + elemCs + ")(" + rhs + ");";
            }

            Match ptrDeclMatch = Regex.Match(line, @"^(?:(?:static|const)\s+)*([A-Za-z_][\w:<>]*)\s*\*\s*([A-Za-z_]\w*)(?:\s*=\s*(.+))?;$");
            if (ptrDeclMatch.Success && !IsControlKeyword(ptrDeclMatch.Groups[1].Value))
            {
                string rawType = ptrDeclMatch.Groups[1].Value.Trim();
                string varName = CppTextUtils.SanitizeIdentifier(ptrDeclMatch.Groups[2].Value.Trim());
                string rhsRaw = ptrDeclMatch.Groups[3].Success ? ptrDeclMatch.Groups[3].Value.Trim() : string.Empty;

                if ((rawType == "char" || rawType == "wchar_t" || rawType == "TCHAR")
                    && locals != null && locals.IteratedCharPointers.Contains(varName))
                {
                    locals.SetLocal(varName, new LocalVarInfo
                    {
                        CSharpType = "CppPointer<char>",
                        IsCppPointer = true,
                        PointedElementType = "char"
                    });
                    if (string.IsNullOrEmpty(rhsRaw))
                        return "CppPointer<char> " + varName + " = default(CppPointer<char>);";
                    string rhsChar = TranslateExpressionCore(rhsRaw, currentClass, locals, ref todoCount);
                    if (rhsChar == "0" || rhsChar == "null")
                        return "CppPointer<char> " + varName + " = default(CppPointer<char>);";
                    return "CppPointer<char> " + varName + " = CppRuntime.ToCharPointer(" + rhsChar + ");";
                }

                var mapped = _typeMapper.MapType(rawType + "*", false, false, currentClass);

                var varInfo = BuildVarInfo(mapped);
                locals.SetLocal(varName, varInfo);

                if (string.IsNullOrEmpty(rhsRaw))
                    return mapped.CSharpType + " " + varName + " = default(" + mapped.CSharpType + ");";

                string rhs = TranslateExpressionCore(rhsRaw, currentClass, locals, ref todoCount);
                if (rhs == "0" && varInfo.IsReferenceType) rhs = "null";
                if (varInfo.IsString)
                {
                    Match newCharArr = Regex.Match(rhs, @"^new\s+char\s*\[\s*(.+)\s*\]$");
                    if (newCharArr.Success)
                        rhs = "CppRuntime.AllocCharString(" + newCharArr.Groups[1].Value.Trim() + ")";
                }
                if (varInfo.IsCppPointer && !rhs.StartsWith("CppPointer<") && !rhs.StartsWith("new CppPointer<") && !rhs.StartsWith("default(") && rhs != "null")
                    rhs = mapped.CSharpType + ".FromObject(" + rhs + ")";
                return mapped.CSharpType + " " + varName + " = " + rhs + ";";
            }

            Match localArrMatch = Regex.Match(line, @"^(?:(?:static|const)\s+)*([A-Za-z_][\w:<>]*(?:\s+(?:int|long|short|char|double))?)\s+([A-Za-z_]\w*)\s*\[\s*([^\]]*)\s*\](?:\s*\[\s*([^\]]+)\s*\])?\s*(?:=\s*(.+))?;$");
            if (localArrMatch.Success && !IsControlKeyword(localArrMatch.Groups[1].Value))
            {
                string rawType = localArrMatch.Groups[1].Value.Trim();
                string varName = CppTextUtils.SanitizeIdentifier(localArrMatch.Groups[2].Value.Trim());
                string dim1Raw = localArrMatch.Groups[3].Value.Trim();
                string dim1 = string.IsNullOrEmpty(dim1Raw) ? string.Empty : TranslateExpressionCore(dim1Raw, currentClass, locals, ref todoCount);
                string dim2 = localArrMatch.Groups[4].Success ? TranslateExpressionCore(localArrMatch.Groups[4].Value.Trim(), currentClass, locals, ref todoCount) : string.Empty;
                string initRaw = localArrMatch.Groups[5].Success ? localArrMatch.Groups[5].Value.Trim() : string.Empty;

                if ((rawType == "char" || rawType == "wchar_t" || rawType == "TCHAR") && string.IsNullOrEmpty(dim2))
                {
                    locals.SetLocal(varName, new LocalVarInfo { CSharpType = "string", IsString = true, IsReferenceType = true });
                    string initExpr = string.IsNullOrEmpty(initRaw) ? "string.Empty" : TranslateExpressionCore(initRaw, currentClass, locals, ref todoCount);
                    return "string " + varName + " = " + initExpr + ";";
                }

                string elemCs = _typeMapper.MapType(rawType, false, false, currentClass).CSharpType;
                if (!string.IsNullOrEmpty(dim2))
                {
                    locals.SetLocal(varName, new LocalVarInfo { CSharpType = elemCs + "[,]", IsReferenceType = true });
                    return elemCs + "[,] " + varName + " = new " + elemCs + "[" + dim1 + ", " + dim2 + "];";
                }

                locals.SetLocal(varName, new LocalVarInfo { CSharpType = elemCs + "[]", IsReferenceType = true });
                if (!string.IsNullOrEmpty(initRaw) && initRaw.StartsWith("{"))
                    return elemCs + "[] " + varName + " = new " + elemCs + "[] " + TranslateExpressionCore(initRaw, currentClass, locals, ref todoCount) + ";";

                bool isStruct = _symbols.IsKnownStruct(elemCs, currentClass);
                if (isStruct)
                    return elemCs + "[] " + varName + " = CppRuntime.NewArray<" + elemCs + ">(" + dim1 + ");";
                return elemCs + "[] " + varName + " = new " + elemCs + "[" + dim1 + "];";
            }

            Match localDeclMatch = Regex.Match(line, @"^((?:(?:const|static|constexpr)\s+)*)((?:unsigned\s+|signed\s+|long\s+|short\s+)*[A-Za-z_][\w:]*(?:\s*<[^;{}()=]*>)?)\s+([A-Za-z_]\w*)\s*=\s*(.+);$");
            if (localDeclMatch.Success && !IsControlKeyword(localDeclMatch.Groups[2].Value.Trim()))
            {
                string quals = localDeclMatch.Groups[1].Value;
                bool hadConst = Regex.IsMatch(quals, @"\bconst(?:expr)?\b");
                string rawType = localDeclMatch.Groups[2].Value.Trim();
                string varName = CppTextUtils.SanitizeIdentifier(localDeclMatch.Groups[3].Value.Trim());
                string rhsRaw = localDeclMatch.Groups[4].Value.Trim();

                var mapped = _typeMapper.MapType(rawType, false, false, currentClass);
                string rhs;
                if (rhsRaw.StartsWith("{") && rhsRaw.EndsWith("}") && mapped.CSharpType != "Guid")
                {
                    rhs = TranslateAggregateBraceInitializer(mapped.CSharpType, rhsRaw, currentClass, locals, ref todoCount);
                }
                else
                {
                    rhs = TranslateExpressionCore(rhsRaw, currentClass, locals, ref todoCount);
                }

                if (mapped.CSharpType == "bool")
                {
                    if (rhs == "0") rhs = "false";
                    else if (rhs == "1") rhs = "true";
                }
                else if (mapped.CSharpType == "float")
                {
                    rhs = EnsureFloatLiteralSuffix(rhs);
                }
                else if (mapped.CSharpType == "Guid")
                {
                    rhs = TranslateGuidInitializer(rhs);
                }
                else if (IsIntegralNumericCSharpType(mapped.CSharpType))
                {
                    rhs = CastUnscopedEnumIfNeeded(rhs, mapped.CSharpType);
                }
                else if (_options.ConvertStructsToClasses && _symbols.IsKnownStruct(mapped.CSharpType, currentClass) && !mapped.IsCppPointer)
                {
                    if (ShouldWrapStructClone(rhsRaw, rhs))
                        rhs = "(" + rhs + " != null ? " + rhs + ".Clone() : null)";
                }

                locals.SetLocal(varName, BuildVarInfo(mapped));

                bool canBeConst = hadConst && IsCompileTimeLiteral(rhs) && CppTypeMapper.IsPrimitiveOrValueType(mapped.CSharpType);
                string constPrefix = canBeConst ? "const " : string.Empty;
                return constPrefix + mapped.CSharpType + " " + varName + " = " + rhs + ";";
            }

            Match uninitLocalMatch = Regex.Match(line, @"^(?:static\s+)?((?:unsigned\s+|signed\s+|long\s+|short\s+)*[A-Za-z_][\w:]*(?:\s*<[^;{}()=]*>)?)\s+([A-Za-z_]\w*)\s*;$");
            if (uninitLocalMatch.Success && !IsControlKeyword(uninitLocalMatch.Groups[1].Value.Trim()))
            {
                string rawType = uninitLocalMatch.Groups[1].Value.Trim();
                string varName = CppTextUtils.SanitizeIdentifier(uninitLocalMatch.Groups[2].Value.Trim());
                var mapped = _typeMapper.MapType(rawType, false, false, currentClass);

                locals.SetLocal(varName, BuildVarInfo(mapped));

                if (mapped.IsString)
                    return "string " + varName + " = string.Empty;";
                if (CppTypeMapper.IsPrimitiveOrValueType(mapped.CSharpType))
                    return mapped.CSharpType + " " + varName + " = default(" + mapped.CSharpType + ");";
                if (_symbols.IsKnownStruct(mapped.CSharpType, currentClass)
                    || _symbols.Classes.ContainsKey(mapped.CSharpType)
                    || mapped.CSharpType.StartsWith("CCommand<")
                    || mapped.CSharpType.StartsWith("CppPair<")
                    || mapped.CSharpType == "CDataSource"
                    || mapped.CSharpType == "CSession"
                    || mapped.CSharpType == "CFileFind"
                    || mapped.CSharpType == "CFileStatus"
                    || mapped.CSharpType == "CFile"
                    || mapped.CSharpType == "CStdioFile"
                    || mapped.CSharpType == "STARTUPINFO"
                    || mapped.CSharpType == "PROCESS_INFORMATION"
                    || mapped.CSharpType == "COORD"
                    || mapped.CSharpType == "CTime"
                    || mapped.CSharpType == "CTimeSpan"
                    || mapped.CSharpType == "CDBErrorInfo"
                    || mapped.CSharpType == "CDBPropSet"
                    || mapped.CSharpType.StartsWith("CList<")
                    || mapped.CSharpType.StartsWith("List<")
                    || mapped.CSharpType.StartsWith("Dictionary<")
                    || mapped.CSharpType.StartsWith("HashSet<")
                    || mapped.CSharpType.StartsWith("Queue<")
                    || mapped.CSharpType.StartsWith("Stack<"))
                {
                    return mapped.CSharpType + " " + varName + " = new " + mapped.CSharpType + "();";
                }

                return mapped.CSharpType + " " + varName + " = default(" + mapped.CSharpType + ");";
            }

            Match ctorLocalMatch = Regex.Match(line, @"^([A-Za-z_][\w:]*(?:\s*<[^;{}()=]*>)?)\s+([A-Za-z_]\w*)\s*\((.*)\)\s*;$");
            if (ctorLocalMatch.Success && !IsControlKeyword(ctorLocalMatch.Groups[1].Value))
            {
                string rawType = ctorLocalMatch.Groups[1].Value.Trim();
                string varName = CppTextUtils.SanitizeIdentifier(ctorLocalMatch.Groups[2].Value.Trim());
                string rawArgs = ctorLocalMatch.Groups[3].Value.Trim();

                if (rawType == "CString" || rawType == "CStringA" || rawType == "CStringW" || rawType == "std::string" || rawType == "string")
                {
                    locals.SetLocal(varName, new LocalVarInfo { CSharpType = "string", IsString = true, IsReferenceType = true });
                    string argsCs = string.IsNullOrEmpty(rawArgs) ? "string.Empty" : TranslateExpressionCore(rawArgs, currentClass, locals, ref todoCount);
                    return "string " + varName + " = " + argsCs + ";";
                }

                bool isKnownType = _symbols.Classes.ContainsKey(rawType)
                    || _symbols.IsKnownStruct(rawType, currentClass)
                    || rawType == "CDBPropSet"
                    || rawType == "CFileFind"
                    || rawType == "CDBErrorInfo"
                    || rawType.StartsWith("CCommand<")
                    || rawType.Contains("<");

                if (isKnownType)
                {
                    var mapped = _typeMapper.MapType(rawType, false, false, currentClass);
                    locals.SetLocal(varName, BuildVarInfo(mapped));
                    string argsCs = TranslateExpressionCore(rawArgs, currentClass, locals, ref todoCount);
                    return mapped.CSharpType + " " + varName + " = new " + mapped.CSharpType + "(" + argsCs + ");";
                }
            }

            // Chained pointer assignment to 0: firstPtr = lastPtr = 0; -> firstPtr = lastPtr = null;
            Match chainedZero = Regex.Match(line, @"^([A-Za-z_]\w*(?:(?:\.|->)[A-Za-z_]\w*)*)\s*=\s*([A-Za-z_]\w*(?:(?:\.|->)[A-Za-z_]\w*)*)\s*=\s*0\s*;$");
            if (chainedZero.Success)
            {
                string rawLhs1 = chainedZero.Groups[1].Value.Trim();
                string rawLhs2 = chainedZero.Groups[2].Value.Trim();
                LocalVarInfo i1 = null, i2 = null;
                if (locals != null)
                {
                    locals.TryGetValue(rawLhs1, out i1);
                    locals.TryGetValue(rawLhs2, out i2);
                }
                if ((i1 != null && i1.IsReferenceType) || (i2 != null && i2.IsReferenceType)
                    || _symbols.IsReferencePointerField(ExtractLeafName(rawLhs1), currentClass)
                    || _symbols.IsReferencePointerField(ExtractLeafName(rawLhs2), currentClass))
                {
                    string l1 = TranslateExpressionCore(rawLhs1, currentClass, locals, ref todoCount);
                    string l2 = TranslateExpressionCore(rawLhs2, currentClass, locals, ref todoCount);
                    return l1 + " = " + l2 + " = null;";
                }
            }

            string rawAssignLhs, rawAssignRhs;
            if (TrySplitTopLevelAssignment(line, out rawAssignLhs, out rawAssignRhs))
            {
                string lhs = TranslateExpressionCore(rawAssignLhs, currentClass, locals, ref todoCount);
                string rhs = TranslateExpressionCore(rawAssignRhs, currentClass, locals, ref todoCount);

                LocalVarInfo lhsInfo = null;
                if (locals != null) locals.TryGetValue(rawAssignLhs, out lhsInfo);

                string leaf = ExtractLeafName(rawAssignLhs);
                if ((lhsInfo != null && lhsInfo.IsFloat) || _symbols.IsFloatField(leaf, currentClass))
                {
                    rhs = EnsureFloatLiteralSuffix(rhs);
                }

                if (lhsInfo != null && IsIntegralNumericCSharpType(lhsInfo.CSharpType))
                {
                    rhs = CastUnscopedEnumIfNeeded(rhs, lhsInfo.CSharpType);
                }

                if (lhsInfo != null && lhsInfo.IsString)
                {
                    Match newCharArr = Regex.Match(rhs, @"^new\s+char\s*\[\s*(.+)\s*\]$");
                    if (newCharArr.Success)
                        rhs = "CppRuntime.AllocCharString(" + newCharArr.Groups[1].Value.Trim() + ")";
                }

                if (rhs == "0" && ((lhsInfo != null && lhsInfo.IsReferenceType) || _symbols.IsReferencePointerField(leaf, currentClass)))
                {
                    rhs = "null";
                }

                if (rhs == "null")
                {
                    string knownFieldCs = ResolveAssignedMemberType(rawAssignLhs, currentClass, locals);
                    if (knownFieldCs == "IntPtr")
                        rhs = "IntPtr.Zero";
                    else if (IsIntegralNumericCSharpType(knownFieldCs))
                        rhs = "0";
                }

                if (lhsInfo != null && lhsInfo.IsCppPointer && !rhs.StartsWith("CppPointer<") && !rhs.StartsWith("new CppPointer<") && !rhs.StartsWith("default(") && rhs != "null")
                {
                    LocalVarInfo rhsInfo = null;
                    if (locals == null || !locals.TryGetValue(rhs, out rhsInfo) || !rhsInfo.IsCppPointer)
                    {
                        rhs = lhsInfo.CSharpType + ".FromObject(" + rhs + ")";
                    }
                }

                if (lhsInfo != null && lhsInfo.IsReferenceType)
                {
                    LocalVarInfo rhsInfo = null;
                    if (locals != null && locals.TryGetValue(rhs, out rhsInfo) && rhsInfo.CSharpType.StartsWith("CCommand<"))
                    {
                        rhs = rhs + ".GetRow() as " + lhsInfo.CSharpType;
                    }
                    else if (_options.ConvertStructsToClasses && _symbols.IsKnownStruct(lhsInfo.CSharpType, currentClass)
                        && ShouldWrapStructClone(rawAssignRhs, rhs))
                    {
                        rhs = "(" + rhs + " != null ? " + rhs + ".Clone() : null)";
                    }
                }

                return lhs + " = " + rhs + ";";
            }

            return TranslateExpressionCore(line, currentClass, locals, ref todoCount);
        }

        private string TryTranslateInlineControlStatement(string line, CppClassModel currentClass, ScopedLocalsView locals, bool isBoolMethod, bool isIntMethod, ref int todoCount)
        {
            if (string.IsNullOrEmpty(line) || !line.EndsWith(";")) return null;

            // Match "else <stmt>;"
            if (Regex.IsMatch(line, @"^else\s+(?!if\b)"))
            {
                string inner = line.Substring(4).Trim();
                if (!inner.StartsWith("{"))
                {
                    int innerTodos;
                    string innerCs = TranslateStatementLine(inner, currentClass, locals, isBoolMethod, isIntMethod, out innerTodos);
                    todoCount += innerTodos;
                    return "else " + innerCs;
                }
                return null;
            }

            // Match "if (...) <stmt>;", "else if (...) <stmt>;", "while (...) <stmt>;", "for (...) <stmt>;"
            Match m = Regex.Match(line, @"^((?:else\s+)?(?:if|while|for))\s*\(");
            if (!m.Success) return null;

            int openParen = line.IndexOf('(', m.Index);
            int closeParen = CppTextUtils.FindMatchingDelimiter(line, openParen, '(', ')');
            if (closeParen < 0 || closeParen >= line.Length - 1) return null;

            string rest = line.Substring(closeParen + 1).Trim();
            if (string.IsNullOrEmpty(rest) || rest == ";" || rest.StartsWith("{")) return null;

            string headerPart = line.Substring(0, closeParen + 1);
            string headerCs = TranslateExpressionCore(headerPart, currentClass, locals, ref todoCount);
            int bodyTodos;
            string bodyCs = TranslateStatementLine(rest, currentClass, locals, isBoolMethod, isIntMethod, out bodyTodos);
            todoCount += bodyTodos;
            return headerCs + " " + bodyCs;
        }

        private static bool TrySplitTopLevelAssignment(string line, out string lhs, out string rhs)
        {
            lhs = null;
            rhs = null;
            if (string.IsNullOrEmpty(line) || !line.EndsWith(";")) return false;

            string body = line.Substring(0, line.Length - 1).Trim();
            int paren = 0, bracket = 0, brace = 0;
            bool inStr = false, inChar = false;
            int eqIdx = -1;

            for (int i = 0; i < body.Length; i++)
            {
                char c = body[i];
                char prev = i > 0 ? body[i - 1] : '\0';
                char next = i + 1 < body.Length ? body[i + 1] : '\0';

                if (inStr) { if (c == '\\') i++; else if (c == '"') inStr = false; continue; }
                if (inChar) { if (c == '\\') i++; else if (c == '\'') inChar = false; continue; }
                if (c == '"') { inStr = true; continue; }
                if (c == '\'') { inChar = true; continue; }
                if (c == '(') paren++;
                else if (c == ')' && paren > 0) paren--;
                else if (c == '[') bracket++;
                else if (c == ']' && bracket > 0) bracket--;
                else if (c == '{') brace++;
                else if (c == '}' && brace > 0) brace--;
                else if (c == '=' && paren == 0 && bracket == 0 && brace == 0)
                {
                    if (next == '=' || prev == '=' || prev == '!' || prev == '<' || prev == '>'
                        || prev == '+' || prev == '-' || prev == '*' || prev == '/' || prev == '%'
                        || prev == '&' || prev == '|' || prev == '^')
                        continue;
                    eqIdx = i;
                    break;
                }
            }

            if (eqIdx <= 0) return false;
            string leftCandidate = body.Substring(0, eqIdx).Trim();
            if (!Regex.IsMatch(leftCandidate, @"^[A-Za-z_]\w*(?:(?:\.|->)[A-Za-z_]\w*|\[\s*[^\]]+\s*\])*$"))
                return false;

            lhs = leftCandidate;
            rhs = body.Substring(eqIdx + 1).Trim();
            return !string.IsNullOrEmpty(rhs);
        }

        private string TryTranslateMultiVarDeclaration(string line, CppClassModel currentClass, ScopedLocalsView locals, ref int todoCount)
        {
            Match m = Regex.Match(line, @"^(?:(?:static|const)\s+)*((?:unsigned\s+|signed\s+|long\s+|short\s+)*[A-Za-z_][\w:<>]*)(?:\s+|(?=[*&]))(.+);$");
            if (!m.Success) return null;

            string rawType = m.Groups[1].Value.Trim();
            if (IsControlKeyword(rawType)) return null;

            int ltIdx = rawType.IndexOf('<');
            string baseTypeName = ltIdx > 0 ? rawType.Substring(0, ltIdx).Trim() : rawType;

            bool isKnownType = CppTypeMapper.IsKnownPrimitiveName(rawType)
                || _symbols.Classes.ContainsKey(baseTypeName)
                || _symbols.Typedefs.ContainsKey(baseTypeName)
                || _symbols.EnumNames.Contains(baseTypeName)
                || _symbols.IsKnownStruct(baseTypeName, currentClass);
            if (!isKnownType) return null;

            string rest = m.Groups[2].Value.Trim();
            var parts = CppTextUtils.SplitTopLevel(rest, ',', true);
            if (parts.Count < 2) return null;

            var statements = new List<string>();
            var pendingVars = new List<Tuple<string, LocalVarInfo>>();

            foreach (var rawPart in parts)
            {
                string part = rawPart.Trim();
                if (string.IsNullOrEmpty(part)) return null;

                string ptrPart = string.Empty;
                while (part.StartsWith("*") || part.StartsWith("&"))
                {
                    ptrPart += part[0];
                    part = part.Substring(1).Trim();
                }

                string effectiveCppType = rawType + ptrPart;
                var mapped = _typeMapper.MapType(effectiveCppType, false, false, currentClass);
                var varInfo = BuildVarInfo(mapped);

                int eqIdx = part.IndexOf('=');
                Match ctorDecl = (eqIdx < 0) ? Regex.Match(part, @"^([A-Za-z_]\w*)\s*\((.*)\)$") : Match.Empty;
                string lhs;
                string initRaw;
                if (ctorDecl.Success)
                {
                    lhs = ctorDecl.Groups[1].Value.Trim();
                    string cArgs = ctorDecl.Groups[2].Value.Trim();
                    initRaw = mapped.IsString
                        ? (string.IsNullOrEmpty(cArgs) ? "string.Empty" : cArgs)
                        : "new " + mapped.CSharpType + "(" + cArgs + ")";
                }
                else
                {
                    lhs = eqIdx > 0 ? part.Substring(0, eqIdx).Trim() : part;
                    initRaw = eqIdx > 0 ? part.Substring(eqIdx + 1).Trim() : string.Empty;
                }

                if (!Regex.IsMatch(lhs, @"^[A-Za-z_]\w*$")) return null;

                string varName = CppTextUtils.SanitizeIdentifier(lhs);
                pendingVars.Add(Tuple.Create(varName, varInfo));

                string initExpr;
                if (!string.IsNullOrEmpty(initRaw))
                {
                    initExpr = TranslateExpressionCore(initRaw, currentClass, locals, ref todoCount);
                    if (mapped.CSharpType == "float") initExpr = EnsureFloatLiteralSuffix(initExpr);
                    if (initExpr == "0" && varInfo.IsReferenceType) initExpr = "null";
                    if (varInfo.IsCppPointer && !initExpr.StartsWith("CppPointer<") && !initExpr.StartsWith("new CppPointer<") && !initExpr.StartsWith("default(") && initExpr != "null")
                        initExpr = mapped.CSharpType + ".FromObject(" + initExpr + ")";
                }
                else if (mapped.IsString)
                {
                    initExpr = "string.Empty";
                }
                else if (varInfo.IsReferenceType)
                {
                    initExpr = "null";
                }
                else if (CppTypeMapper.IsPrimitiveOrValueType(mapped.CSharpType))
                {
                    initExpr = "default(" + mapped.CSharpType + ")";
                }
                else
                {
                    initExpr = "default(" + mapped.CSharpType + ")";
                }

                statements.Add(mapped.CSharpType + " " + varName + " = " + initExpr + ";");
            }

            foreach (var pv in pendingVars)
            {
                locals.SetLocal(pv.Item1, pv.Item2);
            }

            return string.Join(" ", statements);
        }


        private string TryTranslateCStringStatement(string line, CppClassModel currentClass, ScopedLocalsView locals, ref int todoCount)
        {
            Match memMatch = Regex.Match(line, @"^memset\s*\((.*)\)\s*;$");
            if (memMatch.Success)
            {
                var args = CppTextUtils.SplitTopLevel(memMatch.Groups[1].Value, ',', false);
                if (args.Count == 3)
                {
                    string rawDest = args[0].Trim();
                    string leaf = ExtractLeafName(rawDest);
                    LocalVarInfo destInfo = null;
                    if (locals != null) locals.TryGetValue(rawDest, out destInfo);
                    if ((destInfo != null && destInfo.IsString) || _symbols.FindCharArraySize(leaf, currentClass) != null)
                    {
                        string destCs = TranslateExpressionCore(rawDest, currentClass, locals, ref todoCount);
                        string valCs = TranslateExpressionCore(args[1].Trim(), currentClass, locals, ref todoCount);
                        string cntCs = TranslateExpressionCore(args[2].Trim(), currentClass, locals, ref todoCount);
                        if (valCs == "0" || valCs == "'\\0'")
                            return destCs + " = string.Empty;";
                        return destCs + " = CppRuntime.MemSetString(" + valCs + ", " + cntCs + ");";
                    }
                }
            }

            Match spMatch = Regex.Match(line, @"^(sprintf_s|sprintf|_snprintf_s|snprintf)\s*\((.*)\)\s*;$");
            if (spMatch.Success)
            {
                string func = spMatch.Groups[1].Value;
                var args = CppTextUtils.SplitTopLevel(spMatch.Groups[2].Value, ',', false);
                for (int i = 0; i < args.Count; i++)
                    args[i] = TranslateExpressionCore(args[i].Trim(), currentClass, locals, ref todoCount);

                bool hasSizeArg = (func == "sprintf_s" || func == "_snprintf_s" || func == "snprintf");
                int fmtIdx = hasSizeArg ? 2 : 1;
                if (args.Count > fmtIdx)
                {
                    string dest = args[0];
                    string fmt = args[fmtIdx];
                    if (args.Count == fmtIdx + 1)
                        return dest + " = CppRuntime.SPrintf(" + fmt + ");";
                    var extra = new List<string>();
                    for (int i = fmtIdx + 1; i < args.Count; i++) extra.Add(args[i]);
                    return dest + " = CppRuntime.SPrintf(" + fmt + ", " + string.Join(", ", extra) + ");";
                }
            }

            Match m = Regex.Match(line, @"^(strncpy_s|strncpy|strcpy_s|strcpy|strcat_s|strcat)\s*\((.*)\)\s*;$");
            if (!m.Success) return null;

            string fn = m.Groups[1].Value;
            var parts = CppTextUtils.SplitTopLevel(m.Groups[2].Value, ',', false);
            for (int i = 0; i < parts.Count; i++)
                parts[i] = TranslateExpressionCore(parts[i].Trim(), currentClass, locals, ref todoCount);

            if ((fn == "strncpy_s" || fn == "strncpy") && parts.Count == 3)
                return parts[0] + " = CppRuntime.StrNCpy(" + parts[1] + ", " + parts[2] + ");";
            if (fn == "strncpy_s" && parts.Count == 4)
                return parts[0] + " = CppRuntime.StrNCpy(" + parts[2] + ", " + parts[3] + ");";
            if ((fn == "strcpy_s" || fn == "strcpy") && parts.Count == 2)
                return parts[0] + " = CppRuntime.StrCpy(" + parts[1] + ");";
            if (fn == "strcpy_s" && parts.Count == 3)
                return parts[0] + " = CppRuntime.StrCpy(" + parts[2] + ");";
            if ((fn == "strcat_s" || fn == "strcat") && parts.Count == 2)
                return parts[0] + " = CppRuntime.StrCat(" + parts[0] + ", " + parts[1] + ");";
            if (fn == "strcat_s" && parts.Count == 3)
                return parts[0] + " = CppRuntime.StrCat(" + parts[0] + ", " + parts[2] + ");";

            return null;
        }

        private string TryTranslateStringCharAssignment(string line, CppClassModel currentClass, ScopedLocalsView locals, ref int todoCount)
        {
            Match m = Regex.Match(line, @"^([A-Za-z_]\w*(?:(?:\.|->)[A-Za-z_]\w*)*)\s*\[\s*([^\]]+)\s*\]\s*=\s*([^;]+)\s*;$");
            if (!m.Success) return null;

            string rawTarget = m.Groups[1].Value.Trim();
            string rawIdx = m.Groups[2].Value.Trim();
            string rawVal = m.Groups[3].Value.Trim();

            bool isStringTarget = false;
            LocalVarInfo info;
            if (locals != null && locals.TryGetValue(rawTarget, out info) && info.IsString)
            {
                isStringTarget = true;
            }
            else
            {
                string leafField = ExtractLeafName(rawTarget);
                if (_symbols.FindCharArraySize(leafField, currentClass) != null)
                    isStringTarget = true;
            }

            if (!isStringTarget) return null;

            string targetCs = TranslateExpressionCore(rawTarget, currentClass, locals, ref todoCount);
            string idxCs = TranslateExpressionCore(rawIdx, currentClass, locals, ref todoCount);
            string valCs = TranslateExpressionCore(rawVal, currentClass, locals, ref todoCount);

            if (valCs == "0" || valCs == "'\\0'" || valCs == "null")
            {
                if (idxCs == "0")
                    return targetCs + " = string.Empty;";
                return targetCs + " = CppRuntime.TruncateAt(" + targetCs + ", " + idxCs + ");";
            }

            return targetCs + " = CppRuntime.SetCharAt(" + targetCs + ", " + idxCs + ", " + valCs + ");";
        }

        public string TranslateExpression(string expr, CppClassModel currentClass, Dictionary<string, LocalVarInfo> locals, ref int todoCount)
        {
            return TranslateExpressionCore(expr, currentClass, locals != null ? new ScopedLocalsView(locals) : null, ref todoCount);
        }

        private string TranslateExpressionCore(string expr, CppClassModel currentClass, ScopedLocalsView locals, ref int todoCount)
        {
            if (string.IsNullOrWhiteSpace(expr)) return string.Empty;
            string s = expr;

            // Convert C++14 numeric digit separators (1'000'000 -> 1_000_000), wide string/char prefixes (L"..." -> "..."), and raw strings R"(...)" -> @"..."
            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"(?<=[0-9A-Fa-f])'(?=[0-9A-Fa-f])", m => "_");
            s = CppTextUtils.NormalizeCppStringAndCharLiterals(s);
            s = ReplaceBalancedCall(s, @"\b(?:_T|TEXT|_TEXT|A2T)\s*\(", inner => inner.Trim());

            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"\bfor\s*\(\s*(ULONG|DWORD|UINT|size_t|LONG|HRESULT|INT|SHORT|USHORT|BYTE)\s+", m =>
            {
                string mapped = _typeMapper.MapType(m.Groups[1].Value, false, false, currentClass).CSharpType;
                return "for (" + mapped + " ";
            });

            s = ReplaceBalancedCall(s, @"\bsizeof\s*\(", inner => ResolveSizeOf(inner.Trim(), currentClass, locals));

            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"\bsizeof\s+([A-Za-z_]\w*(?:(?:\s*->\s*|\.)[A-Za-z_]\w*)*)", m =>
                ResolveSizeOf(m.Groups[1].Value.Trim(), currentClass, locals));

            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"\bnew\s+([A-Za-z_][\w:<>]*)\s*\[([^\]]+)\]", m =>
            {
                string rawType = m.Groups[1].Value.Trim();
                string countExpr = m.Groups[2].Value.Trim();
                string csType = _typeMapper.MapType(rawType, false, false, currentClass).CSharpType;
                if (CppTypeMapper.IsPrimitiveOrValueType(csType) || csType == "string")
                    return "new " + csType + "[" + countExpr + "]";
                return "CppRuntime.NewArray<" + csType + ">(" + countExpr + ")";
            });

            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"\bnew\s+([A-Za-z_][\w.<>]*)(?=\s*(?:;|,|\)|\}|$))", m =>
            {
                return "new " + m.Groups[1].Value + "()";
            });

            s = ReplaceBalancedCall(s, @"\bCString[AW]?\s*\(", inner =>
            {
                string t = inner.Trim();
                return string.IsNullOrEmpty(t) ? "string.Empty" : "Convert.ToString(" + t + ")";
            });
            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"&\s*(""[^""]*"")\s*\[\s*0\s*\]", m => m.Groups[1].Value);
            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"\b(?:assert|ASSERT|_ASSERT)\s*\(", m => "Debug.Assert(");

            s = TranslateCppNamedCasts(s, currentClass);
            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"\(\s*(?:const\s+)?void\s*\*\s*\)", m => "(object)");
            s = TranslateInlinePointerCasts(s, currentClass);

            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"\b([A-Za-z_]\w*)\s*->\s*", m =>
            {
                string ident = m.Groups[1].Value;
                if (ident == "this") return "this.";
                LocalVarInfo info;
                if (locals != null && locals.TryGetValue(ident, out info))
                {
                    if (info.IsCppPointer) return ident + ".Value.";
                    if (info.IsIterator) return ident + ".";
                }
                return ident + ".";
            });

            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"->", m => ".");

            // General unary pointer dereference *p -> p.Value (or *it -> it for foreach iterators)
            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"(?<=^|[=,\(\[?:!&|+\-*/%<>]\s*|\breturn\s+)\*\s*([A-Za-z_]\w*(?:\.[A-Za-z_]\w*)*)", m =>
            {
                string ident = m.Groups[1].Value;
                LocalVarInfo info;
                if (locals != null && locals.TryGetValue(ident, out info))
                {
                    if (info.IsIterator) return ident;
                    if (info.IsCppPointer) return ident + ".Value";
                }
                return m.Value;
            });

            // Normalize alignment spaces before '.' or '->' outside strings/comments
            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"(?<=[A-Za-z0-9_)\]])\s+(\.|->)\s*(?=[A-Za-z_])", m => m.Groups[1].Value);

            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"\b(nullptr|NULL)\b", m => "null");
            s = TranslateCStyleAndWin32Casts(s, currentClass);
            s = RewriteMethodCallArguments(s, currentClass, locals);

            // Rewrite MFC/Win32 out/ref APIs before stripping unary '&'
            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"\bfopen_s\s*\(\s*&\s*([A-Za-z_]\w*)\s*,", m => "CppRuntime.FOpenS(out " + m.Groups[1].Value + ",");
            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"\bGetErrorRecords\s*\(\s*&\s*([A-Za-z_]\w*)\s*\)", m => "GetErrorRecords(out " + m.Groups[1].Value + ")");
            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"\bGetDescription\s*\(\s*&\s*([A-Za-z_]\w*)\s*\)", m => "GetDescription(out " + m.Groups[1].Value + ")");
            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"\bGetSource\s*\(\s*&\s*([A-Za-z_]\w*)\s*\)", m => "GetSource(out " + m.Groups[1].Value + ")");
            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"\.ReadString\s*\(\s*([A-Za-z_]\w*(?:\.[A-Za-z_]\w*)*)\s*\)", m => ".ReadString(ref " + m.Groups[1].Value + ")");
            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"\.GetNext\s*\(\s*([A-Za-z_]\w*(?:\.[A-Za-z_]\w*)*)\s*\)", m => ".GetNext(ref " + m.Groups[1].Value + ")");
            s = ReplaceBalancedCall(s, @"\bFormatMessage\s*\(", inner =>
            {
                var parts = CppTextUtils.SplitTopLevel(inner, ',', false);
                if (parts.Count >= 5)
                {
                    string p5 = Regex.Replace(parts[4].Trim(), @"^(?:\(\s*[A-Za-z_]\w*\s*\)\s*)?&\s*", "out ");
                    parts[4] = p5;
                }
                return "CppRuntime.FormatMessage(" + string.Join(", ", parts) + ")";
            });
            s = ReplaceBalancedCall(s, @"\bReadConsoleOutputCharacter\s*\(", inner =>
            {
                var parts = CppTextUtils.SplitTopLevel(inner, ',', false);
                if (parts.Count == 5)
                {
                    string p2 = Regex.Replace(parts[1].Trim(), @"^ref\s+", "");
                    string p5 = Regex.Replace(parts[4].Trim(), @"^&\s*", "out ");
                    return "CppRuntime.ReadConsoleOutputCharacter(" + parts[0].Trim() + ", ref " + p2 + ", " + parts[2].Trim() + ", " + parts[3].Trim() + ", " + p5 + ")";
                }
                return "CppRuntime.ReadConsoleOutputCharacter(" + inner + ")";
            });
            s = ReplaceBalancedCall(s, @"\bWNetGetConnection\s*\(", inner =>
            {
                var parts = CppTextUtils.SplitTopLevel(inner, ',', false);
                if (parts.Count == 3)
                {
                    string p2 = Regex.Replace(parts[1].Trim(), @"^ref\s+", "");
                    return "CppRuntime.WNetGetConnection(" + parts[0].Trim() + ", ref " + p2 + ", " + parts[2].Trim() + ")";
                }
                return "CppRuntime.WNetGetConnection(" + inner + ")";
            });
            s = Regex.Replace(s, @"(?<![.\w])([A-Za-z_]\w*(?:\.[A-Za-z_]\w*)*)\.GetEnvironmentVariable(?:A|W)?\s*\(([^)]+)\)", m =>
            {
                if (CppTextUtils.IsInsideCommentOrString(s, m.Index)) return m.Value;
                string targetExpr = m.Groups[1].Value.Replace("->", ".");
                return "CppRuntime.GetEnvironmentVariable(out " + targetExpr + ", " + m.Groups[2].Value.Trim() + ")";
            });
            s = ReplaceBalancedCall(s, @"\.GetErrorInfo\s*\(", inner =>
            {
                var parts = CppTextUtils.SplitTopLevel(inner, ',', false);
                if (parts.Count == 3)
                {
                    string p3 = Regex.Replace(parts[2].Trim(), @"^&\s*", "out ");
                    return ".GetErrorInfo(" + parts[0].Trim() + ", " + parts[1].Trim() + ", " + p3 + ")";
                }
                return ".GetErrorInfo(" + inner + ")";
            });
            s = ReplaceBalancedCall(s, @"(?<!\.)\bGetErrorInfo\s*\(", inner =>
            {
                var parts = CppTextUtils.SplitTopLevel(inner, ',', false);
                if (parts.Count == 2)
                {
                    string p2 = Regex.Replace(parts[1].Trim(), @"^&\s*", "out ");
                    return "CppRuntime.GetErrorInfo(" + parts[0].Trim() + ", " + p2 + ")";
                }
                return "CppRuntime.GetErrorInfo(" + inner + ")";
            });

            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"(?<![A-Za-z0-9_&])&\s*(?!&)([A-Za-z_]\w*(?:\.[A-Za-z_]\w*)*)\s*\[\s*0\s*\]", m => m.Groups[1].Value);
            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"(?<!&)(?<=^|[=,\(\?:]\s*|\breturn\s+|\(object\)\s*)&\s*(?!&)(?=[A-Za-z_\(])", m => string.Empty);

            // Strip remaining unary address-of at start of RHS or after =, return, (, ,, ?, : (never touches && or binary &)
            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"(?<!&)(?<=^|[=,\(\?:]\s*|\breturn\s+)&\s*(?!&)([A-Za-z_]\w*(?:\.[A-Za-z_]\w*)*)\b", m => m.Groups[1].Value);

            if (currentClass != null && currentClass.BaseClasses.Count > 0)
            {
                foreach (var baseCls in currentClass.BaseClasses)
                {
                    string cleanBase = CppTypeMapper.CleanQualifiedName(baseCls);
                    s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"\b" + Regex.Escape(cleanBase) + @"\s*::\s*", m => "base.");
                }
            }

            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"\bstd::(min|max)\s*\(", m =>
                m.Groups[1].Value == "min" ? "Math.Min(" : "Math.Max(");
            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"\b(?:std::)?make_pair\s*\(", m => "CppRuntime.MakePair(");
            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"\b(?:std::)?(?:make_shared|make_unique)\s*<([^>]+)>\s*\(", m =>
            {
                string csType = _typeMapper.MapType(m.Groups[1].Value.Trim(), false, false, currentClass).CSharpType;
                return "new " + csType + "(";
            });
            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"\bsscanf(?:_s)?\s*\(", m => "CppRuntime.SScanF(");

            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"(?<!\.)(?:\bstd::)?\b([A-Za-z_]\w*)\s*\(", m =>
            {
                string fn = m.Groups[1].Value;
                string mapped;
                if (MathFuncMap.TryGetValue(fn, out mapped))
                    return mapped + "(";
                return m.Value;
            });

            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"(?<!\.)\bstrlen\s*\(", m => "CppRuntime.StrLen(");
            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"(?<!\.)\bstrcmp\s*\(", m => "CppRuntime.StrCmp(");
            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"(?<!\.)\bstrncmp\s*\(", m => "CppRuntime.StrNCmp(");
            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"(?<!\.)\b(?:_stricmp|stricmp|strcasecmp)\s*\(", m => "CppRuntime.StrICmp(");
            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"(?<!\.)\batoi\s*\(", m => "CppRuntime.AToI(");
            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"(?<!\.)\batol\s*\(", m => "CppRuntime.AToL(");
            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"(?<!\.)\batof\s*\(", m => "CppRuntime.AToF(");
            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"(?<!\.)\bmemset\s*\(", m => "CppRuntime.MemSet(");
            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"(?<!\.)\bmemcpy(?:_s)?\s*\(", m => "CppRuntime.MemCpy(");
            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"(?<!\.)\bsprintf(?:_s)?\s*\(", m => "CppRuntime.SPrintf(");
            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"(?<!\.)\bFAILED\s*\(", m => "CppRuntime.Failed(");
            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"(?<!\.)\bSUCCEEDED\s*\(", m => "CppRuntime.Succeeded(");
            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"(?<!\.)\bCoInitializeEx\s*\(", m => "CppRuntime.CoInitializeEx(");
            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"(?<!\.)\bCoUninitialize\s*\(", m => "CppRuntime.CoUninitialize(");
            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"(?<!\.)\bSysFreeString\s*\(", m => "CppRuntime.SysFreeString(");
            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"(?<!\.)\bGetUserDefaultLCID\s*\(", m => "CppRuntime.GetUserDefaultLCID(");
            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"(?<!\.)\bMessageBox\s*\(", m => "CppRuntime.MessageBox(");
            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"(?<!\.)\bCopyFile\s*\(", m => "CppRuntime.CopyFile(");
            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"(?<!\.)\bDeleteFile\s*\(", m => "CppRuntime.DeleteFile(");
            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"(?<!\.)\brename\s*\(", m => "CppRuntime.RenameFile(");
            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"(?<!\.)\bGetModuleFileName\s*\(", m => "CppRuntime.GetModuleFileName(");
            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"(?<!\.)\bprintf(?:_s)?\s*\(", m => "CppRuntime.PrintF(");
            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"(?<!\.)\bfprintf(?:_s)?\s*\(", m => "CppRuntime.FPrintF(");
            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"(?<!\.)\bfclose\s*\(", m => "CppRuntime.FClose(");
            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"(?<!\.)\b_getpid\s*\(", m => "CppRuntime.GetPid(");
            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"(?<!\.)\b_chdir\s*\(", m => "CppRuntime.ChDir(");
            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"(?<!\.)\b_putenv\s*\(", m => "CppRuntime.PutEnv(");
            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"(?<!\.)\bsystem\s*\(", m => "CppRuntime.System(");
            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"(?<!\.)\bisdigit\s*\(", m => "CppRuntime.IsDigit(");
            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"(?<!\.)\bSleep\s*\(", m => "CppRuntime.Sleep(");
            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"(?<!\.)(?:\bstd::)?\bsetw\s*\(", m => "CppRuntime.SetW(");
            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"(?<!\.)\bCreateDirectory\s*\(", m => "CppRuntime.CreateDirectory(");
            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"(?<!\.)\bPathIsDirectory\s*\(", m => "CppRuntime.PathIsDirectory(");
            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"(?<!\.)\bSetEnvironmentVariable\s*\(", m => "CppRuntime.SetEnvironmentVariable(");
            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"(?<!\.)\bCreateEvent\s*\(", m => "CppRuntime.CreateEvent(");
            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"(?<!\.)\bSetEvent\s*\(", m => "CppRuntime.SetEvent(");
            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"(?<!\.)\bCreateProcess\s*\(", m => "CppRuntime.CreateProcess(");
            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"(?<!\.)\bTerminateProcess\s*\(", m => "CppRuntime.TerminateProcess(");
            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"(?<!\.)\bCloseHandle\s*\(", m => "CppRuntime.CloseHandle(");
            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"(?<!\.)\bWaitForSingleObject\s*\(", m => "CppRuntime.WaitForSingleObject(");
            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"(?<!\.)\bWaitForMultipleObjects\s*\(", m => "CppRuntime.WaitForMultipleObjects(");
            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"(?<!\.)\bGetStdHandle\s*\(", m => "CppRuntime.GetStdHandle(");
            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"(?<!\.)\bSetConsoleScreenBufferSize\s*\(", m => "CppRuntime.SetConsoleScreenBufferSize(");
            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"(?<!\.)\bSetConsoleTitle\s*\(", m => "CppRuntime.SetConsoleTitle(");
            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"(?<!\.)\bSetConsoleCtrlHandler\s*\(", m => "CppRuntime.SetConsoleCtrlHandler(");
            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"(?<!\.)\bFreeConsole\s*\(", m => "CppRuntime.FreeConsole(");
            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"(?<!\.)\bGetLastError\s*\(", m => "CppRuntime.GetLastError(");
            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"(?<!\.)\bMAKELANGID\s*\(", m => "CppRuntime.MakeLangId(");
            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"(?<!\.)\bLocalFree\s*\(", m => "CppRuntime.LocalFree(");
            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"\b([A-Za-z_]\w*)\.GetBuffer\s*\([^)]*\)", m => m.Groups[1].Value);
            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"\.GetString\s*\(\s*\)", m => "");
            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"\bCppRuntime\.DeleteFile\s*\(([^)]+)\)\s*==\s*0\b", m => "!CppRuntime.DeleteFile(" + m.Groups[1].Value.Trim() + ")");
            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"\bCppRuntime\.DeleteFile\s*\(([^)]+)\)\s*!=\s*0\b", m => "CppRuntime.DeleteFile(" + m.Groups[1].Value.Trim() + ")");
            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"\b([A-Za-z_]\w*(?:\.[A-Za-z_]\w*)*)\s*\?\s*([^:]+)\s*:\s*([^;)]+)", m =>
            {
                string condIdent = m.Groups[1].Value;
                if (IsKnownStringVar(condIdent, locals))
                    return "!string.IsNullOrEmpty(" + condIdent + ") ? " + m.Groups[2].Value.Trim() + " : " + m.Groups[3].Value.Trim();
                return m.Value;
            });

            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"\b([A-Za-z_]\w*(?:\.[A-Za-z_]\w*)*)\.find\s*\(([^)]+)\)\s*!=\s*\1\.c?end\s*\(\s*\)", m =>
                m.Groups[1].Value + ".ContainsKey(" + m.Groups[2].Value.Trim() + ")");
            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"\b([A-Za-z_]\w*(?:\.[A-Za-z_]\w*)*)\.find\s*\(([^)]+)\)\s*==\s*\1\.c?end\s*\(\s*\)", m =>
                "!" + m.Groups[1].Value + ".ContainsKey(" + m.Groups[2].Value.Trim() + ")");
            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"\.front\s*\(\s*\)", m => "[0]");
            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"\b([A-Za-z_]\w*(?:\.[A-Za-z_]\w*)*)\.back\s*\(\s*\)", m =>
                m.Groups[1].Value + "[" + m.Groups[1].Value + ".Count - 1]");
            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"\.push_back\s*\(", m => ".Add(");
            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"\.emplace_back\s*\(", m => ".Add(");
            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"\.clear\s*\(\s*\)", m => ".Clear()");
            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"\b([A-Za-z_]\w*)\.empty\s*\(\s*\)", m =>
            {
                string ident = m.Groups[1].Value;
                LocalVarInfo info;
                if (locals != null && locals.TryGetValue(ident, out info) && info.IsString)
                    return "string.IsNullOrEmpty(" + ident + ")";
                return ident + ".Count == 0";
            });
            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"\.empty\s*\(\s*\)", m => ".Count == 0");
            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"\b([A-Za-z_]\w*)\.size\s*\(\s*\)", m =>
            {
                string ident = m.Groups[1].Value;
                LocalVarInfo info;
                if (locals != null && locals.TryGetValue(ident, out info) && info.IsString)
                    return ident + ".Length";
                return ident + ".Count";
            });
            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"\.size\s*\(\s*\)", m => ".Count");
            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"\.length\s*\(\s*\)", m => ".Length");
            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"\.GetLength\s*\(\s*\)", m => ".Length");
            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"\.TrimRight\s*\(\s*""([^""]*)""\s*\)", m => ".TrimEnd(\"" + m.Groups[1].Value + "\".ToCharArray())");
            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"\.TrimRight\s*\(", m => ".TrimEnd(");
            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"\.TrimLeft\s*\(\s*""([^""]*)""\s*\)", m => ".TrimStart(\"" + m.Groups[1].Value + "\".ToCharArray())");
            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"\.TrimLeft\s*\(", m => ".TrimStart(");
            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"\.ReverseFind\s*\(", m => ".LastIndexOf(");
            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"\.Mid\s*\(", m => ".Substring(");
            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"\.Find\s*\(", m => ".IndexOf(");
            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"\b([A-Za-z_]\w*(?:\.[A-Za-z_]\w*)*)\.IsEmpty\s*\(\s*\)", m =>
                IsKnownStringVar(m.Groups[1].Value, locals) ? ("string.IsNullOrEmpty(" + m.Groups[1].Value + ")") : m.Value);
            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"\.GetBuffer\s*\([^)]*\)", m => "");
            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"\.ReleaseBuffer\s*\([^)]*\)", m => "");
            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"\.AllocSysString\s*\(\s*\)", m => "");
            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"\.substr\s*\(", m => ".Substring(");
            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"\.c_str\s*\(\s*\)", m => "");
            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"\.find\s*\(", m => ".IndexOf(");

            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"\b([A-Za-z_]\w*)\s*\[\s*([^\]]+)\s*\]\s*(==|!=)\s*'\\0'", m =>
            {
                string ident = m.Groups[1].Value;
                LocalVarInfo info;
                if (locals != null && locals.TryGetValue(ident, out info) && info.IsString)
                    return "CppRuntime.CharAt(" + ident + ", " + m.Groups[2].Value.Trim() + ") " + m.Groups[3].Value + " '\\0'";
                return m.Value;
            });

            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"\bif\s*\(\s*(!\s*)?CppRuntime\.FClose\s*\(([^)]+)\)\s*\)", m =>
            {
                bool neg = m.Groups[1].Success && !string.IsNullOrWhiteSpace(m.Groups[1].Value);
                return "if (CppRuntime.FClose(" + m.Groups[2].Value.Trim() + ")" + (neg ? " == 0)" : " != 0)");
            });

            if (currentClass != null)
            {
                s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"\b(if|while)\s*\(\s*(!\s*)?([A-Za-z_]\w*)\s*\(\s*\)\s*\)", m =>
                {
                    string kw = m.Groups[1].Value;
                    bool neg = m.Groups[2].Success && !string.IsNullOrWhiteSpace(m.Groups[2].Value);
                    string fnName = m.Groups[3].Value;
                    string retCpp = _symbols.GetMethodReturnCppType(currentClass, fnName);
                    if (!string.IsNullOrEmpty(retCpp))
                    {
                        var mappedRet = _typeMapper.MapType(retCpp, false, true, currentClass);
                        if (mappedRet.CSharpType == "int" || mappedRet.CSharpType == "long" || mappedRet.CSharpType == "short" || mappedRet.CSharpType == "uint")
                            return kw + " (" + fnName + "()" + (neg ? " == 0)" : " != 0)");
                        if (mappedRet.IsString)
                            return kw + (neg ? " (string.IsNullOrEmpty(" + fnName + "()))" : " (!string.IsNullOrEmpty(" + fnName + "()))");
                        if (mappedRet.IsCppPointer)
                            return kw + (neg ? " (" + fnName + "().IsNull)" : " (!" + fnName + "().IsNull)");
                        if (!mappedRet.IsVoid && mappedRet.CSharpType != "bool")
                            return kw + " (" + fnName + "()" + (neg ? " == null)" : " != null)");
                    }
                    return m.Value;
                });
            }

            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"\b(if|while)\s*\(\s*(!\s*)?([A-Za-z_]\w*)\.Value\s*\)", m =>
            {
                string kw = m.Groups[1].Value;
                bool negated = m.Groups[2].Success && !string.IsNullOrWhiteSpace(m.Groups[2].Value);
                string ptrIdent = m.Groups[3].Value;
                LocalVarInfo pInfo;
                if (locals != null && locals.TryGetValue(ptrIdent, out pInfo) && pInfo.IsCppPointer)
                {
                    if (pInfo.PointedElementType == "char")
                        return kw + " (" + ptrIdent + ".Value " + (negated ? "== '\\0')" : "!= '\\0')");
                    if (IsIntegralNumericCSharpType(pInfo.PointedElementType))
                        return kw + " (" + ptrIdent + ".Value " + (negated ? "== 0)" : "!= 0)");
                }
                return m.Value;
            });

            // Cast unscoped enum member compared against integral local/field
            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"\b([A-Za-z_]\w*)\s*(==|!=|<=|>=|<|>)\s*([A-Za-z_]\w*(?:\.[A-Za-z_]\w*)?)\b", m =>
            {
                string lhsId = m.Groups[1].Value;
                string op = m.Groups[2].Value;
                string rhsId = m.Groups[3].Value;
                LocalVarInfo lInfo = null;
                if (locals != null && locals.TryGetValue(lhsId, out lInfo) && IsIntegralNumericCSharpType(lInfo.CSharpType))
                {
                    string castRhs = CastUnscopedEnumIfNeeded(rhsId, lInfo.CSharpType);
                    if (castRhs != rhsId)
                        return lhsId + " " + op + " " + castRhs;
                }
                return m.Value;
            });

            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"\b(if|while)\s*\(\s*(\(\([^)]+\)\s+as\s+[A-Za-z_][\w.<>]*\))\s*\)", m =>
                m.Groups[1].Value + " (" + m.Groups[2].Value + " != null)");

            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"\b(if|while)\s*\(\s*(!\s*)?([A-Za-z_]\w*(?:\.[A-Za-z_]\w*)*)\s*\)", m =>
            {
                string kw = m.Groups[1].Value;
                bool negated = m.Groups[2].Success && !string.IsNullOrWhiteSpace(m.Groups[2].Value);
                string exprIdent = m.Groups[3].Value;
                LocalVarInfo info = null;
                bool found = (locals != null && locals.TryGetValue(exprIdent, out info))
                    || (locals != null && locals.TryGetValue(ExtractLeafName(exprIdent), out info));
                if (found && info != null)
                {
                    if (info.IsString)
                        return kw + (negated ? " (string.IsNullOrEmpty(" + exprIdent + "))" : " (!string.IsNullOrEmpty(" + exprIdent + "))");
                    if (info.IsReferenceType)
                        return kw + (negated ? " (" + exprIdent + " == null)" : " (" + exprIdent + " != null)");
                    if (info.IsCppPointer)
                        return kw + (negated ? " (" + exprIdent + ".IsNull)" : " (!" + exprIdent + ".IsNull)");
                    if (info.CSharpType == "int" || info.CSharpType == "uint" || info.CSharpType == "long" || info.CSharpType == "ulong"
                        || info.CSharpType == "short" || info.CSharpType == "ushort" || info.CSharpType == "byte" || info.CSharpType == "sbyte")
                        return kw + " (" + exprIdent + (negated ? " == 0)" : " != 0)");
                }
                else if (_symbols.IsReferencePointerField(ExtractLeafName(exprIdent), currentClass))
                {
                    return kw + (negated ? " (" + exprIdent + " == null)" : " (" + exprIdent + " != null)");
                }
                return m.Value;
            });

            // Handle CppPointer<T> compared to NULL / nullptr / 0 -> IsNull
            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"\b([A-Za-z_]\w*(?:\.[A-Za-z_]\w*)*)\s*(==|!=)\s*(?:0|NULL|nullptr)\b", m =>
            {
                string exprIdent = m.Groups[1].Value;
                string op = m.Groups[2].Value;
                LocalVarInfo info = null;
                bool found = (locals != null && locals.TryGetValue(exprIdent, out info))
                    || (locals != null && locals.TryGetValue(ExtractLeafName(exprIdent), out info));
                if (found && info != null)
                {
                    if (info.IsCppPointer)
                        return op == "==" ? (exprIdent + ".IsNull") : ("!" + exprIdent + ".IsNull");
                    if (info.IsReferenceType)
                        return exprIdent + " " + op + " null";
                }
                else if (_symbols.IsReferencePointerField(ExtractLeafName(exprIdent), currentClass))
                {
                    return exprIdent + " " + op + " null";
                }
                return m.Value;
            });

            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"\b(nullptr|NULL)\b", m => "null");
            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"\bTRUE\b", m => "true");
            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"\bFALSE\b", m => "false");
            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"\bM_PI\b", m => "Math.PI");
            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"\bM_E\b", m => "Math.E");
            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"\bDBL_MAX\b", m => "double.MaxValue");
            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"\bDBL_MIN\b", m => "double.Epsilon");
            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"\bFLT_MAX\b", m => "float.MaxValue");
            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"\b(?:GUID_NULL|IID_NULL|CLSID_NULL)\b", m => "Guid.Empty");
            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"\bINT_MAX\b", m => "int.MaxValue");
            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"\bINT_MIN\b", m => "int.MinValue");
            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"\b(COINIT_MULTITHREADED|MB_OK|S_OK|DB_S_ENDOFROWSET|DBROWSTATUS_S_OK|DBPROPSET_ROWSET|DBPROP_CANFETCHBACKWARDS|DBPROP_IRowsetScroll|DBPROP_IRowsetChange|DBPROP_UPDATABILITY|DBPROPVAL_UP_CHANGE|DBPROPVAL_UP_INSERT|DBPROPVAL_UP_DELETE|STD_OUTPUT_HANDLE|WAIT_OBJECT_0|WAIT_TIMEOUT|INFINITE|NO_ERROR|ERROR_MORE_DATA|ERROR_BAD_DEVICE|ERROR_NOT_CONNECTED|ERROR_CONNECTION_UNAVAIL|STARTF_USESHOWWINDOW|SW_HIDE|SW_NORMAL|CREATE_NEW_PROCESS_GROUP|FORMAT_MESSAGE_ALLOCATE_BUFFER|FORMAT_MESSAGE_FROM_SYSTEM|FORMAT_MESSAGE_IGNORE_INSERTS|LANG_NEUTRAL|SUBLANG_DEFAULT|E2BIG|ENOENT|ENOEXEC|ENOMEM)\b",
                m => "CppRuntime." + m.Groups[1].Value);

            s = RewriteBooleanConditions(s, currentClass, locals);

            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"\b(0x[89A-Fa-f][0-9A-Fa-f]{7})\b", m => "unchecked((int)" + m.Groups[1].Value + ")");

            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"\bstd::", m => "");
            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"::", m => ".");

            // Wrap C++ non-Exception throw statements (handles both standalone "throw -1;" and "else throw \"msg\";")
            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"\bthrow\s+(?!new\b)([^;]+);", m =>
            {
                string thrown = m.Groups[1].Value.Trim();
                if (string.IsNullOrEmpty(thrown)) return m.Value;
                if (thrown.StartsWith("\"") && thrown.EndsWith("\""))
                    return "throw new Exception(" + thrown + ");";
                return "throw new Exception(Convert.ToString(" + thrown + "));";
            });

            if (_options.EmitTodoCommentsForComplexConstructs)
            {
                if (Regex.IsMatch(s, @"\b(asm|__asm|goto|va_list|va_start|va_arg|setjmp|longjmp)\b"))
                {
                    todoCount++;
                    s += " // TODO [CppToCSharp]: Review low-level C++ construct";
                }
            }

            return s;
        }

        private static string ReplaceBalancedCall(string input, string prefixRegexPattern, Func<string, string> buildReplacement)
        {
            if (string.IsNullOrEmpty(input)) return input;
            var rx = new Regex(prefixRegexPattern);
            string s = input;
            int searchStart = 0;
            int guard = 0;

            while (guard++ < 64 && searchStart < s.Length)
            {
                Match m = rx.Match(s, searchStart);
                if (!m.Success) break;
                if (CppTextUtils.IsInsideCommentOrString(s, m.Index))
                {
                    searchStart = m.Index + m.Length;
                    continue;
                }

                int openParen = m.Index + m.Length - 1;
                int closeParen = CppTextUtils.FindMatchingDelimiter(s, openParen, '(', ')');
                if (closeParen < 0)
                {
                    searchStart = m.Index + m.Length;
                    continue;
                }

                string inner = s.Substring(openParen + 1, closeParen - openParen - 1);
                string rep = buildReplacement(inner);
                s = s.Substring(0, m.Index) + rep + s.Substring(closeParen + 1);
                searchStart = m.Index + rep.Length;
            }
            return s;
        }

        private string RewriteMethodCallArguments(string expr, CppClassModel currentClass, ScopedLocalsView locals)
        {
            if (string.IsNullOrEmpty(expr) || !expr.Contains("(")) return expr;
            string s = expr;
            int searchPos = 0;
            int guard = 0;

            while (guard++ < 64 && searchPos < s.Length)
            {
                Match m = Regex.Match(s.Substring(searchPos), @"\b([A-Za-z_]\w*(?:\.[A-Za-z_]\w*)*)\s*\(");
                if (!m.Success) break;

                int absStart = searchPos + m.Index;
                if (CppTextUtils.IsInsideCommentOrString(s, absStart))
                {
                    searchPos = absStart + m.Length;
                    continue;
                }

                string callee = m.Groups[1].Value;
                int openParen = absStart + m.Length - 1;
                int closeParen = CppTextUtils.FindMatchingDelimiter(s, openParen, '(', ')');
                if (closeParen < 0)
                {
                    searchPos = absStart + m.Length;
                    continue;
                }

                if (callee == "if" || callee == "while" || callee == "for" || callee == "switch" || callee == "catch"
                    || callee == "sizeof" || callee == "typeof" || callee.StartsWith("CppRuntime.") || callee.StartsWith("Math."))
                {
                    searchPos = openParen + 1;
                    continue;
                }

                string argsRaw = s.Substring(openParen + 1, closeParen - openParen - 1);
                if (string.IsNullOrWhiteSpace(argsRaw))
                {
                    searchPos = closeParen + 1;
                    continue;
                }

                var rawArgs = CppTextUtils.SplitTopLevel(argsRaw, ',', false);
                string receiverType = null;
                string methodName = callee;
                int lastDot = callee.LastIndexOf('.');
                if (lastDot > 0)
                {
                    string receiverExpr = callee.Substring(0, lastDot);
                    methodName = callee.Substring(lastDot + 1);
                    if (receiverExpr == "this")
                    {
                        receiverType = currentClass != null ? currentClass.Name : null;
                    }
                    else
                    {
                        LocalVarInfo recvInfo = null;
                        if (locals != null)
                        {
                            if (receiverExpr.EndsWith(".Value"))
                            {
                                string basePtr = receiverExpr.Substring(0, receiverExpr.Length - 6);
                                if (locals.TryGetValue(basePtr, out recvInfo) && recvInfo.IsCppPointer)
                                    receiverType = recvInfo.PointedElementType;
                            }
                            else if (locals.TryGetValue(receiverExpr, out recvInfo))
                            {
                                receiverType = recvInfo.IsCppPointer ? recvInfo.PointedElementType : recvInfo.CSharpType;
                            }
                        }
                    }
                }

                List<CppMethodModel> candidates = _symbols.LookupMethodCandidates(currentClass, receiverType, methodName, rawArgs.Count);
                if (candidates.Count > 0)
                {
                    bool anyChanged = false;
                    for (int ai = 0; ai < rawArgs.Count; ai++)
                    {
                        string arg = rawArgs[ai].Trim();
                        if (string.IsNullOrEmpty(arg)) continue;

                        bool allRef = true;
                        bool allCppPtr = true;
                        string commonElemType = null;
                        bool allIntegral = true;
                        string commonIntType = null;
                        bool allStructVal = true;
                        string commonStructType = null;

                        foreach (var cand in candidates)
                        {
                            var mp = _typeMapper.MapType(cand.Parameters[ai].CppType, true, false, currentClass);
                            if (mp.ParamModifier != "ref") allRef = false;
                            if (!mp.IsCppPointer) allCppPtr = false;
                            else
                            {
                                if (commonElemType == null) commonElemType = mp.PointedElementType;
                                else if (commonElemType != mp.PointedElementType) allCppPtr = false;
                            }
                            if (!IsIntegralNumericCSharpType(mp.CSharpType)) allIntegral = false;
                            else
                            {
                                if (commonIntType == null) commonIntType = mp.CSharpType;
                            }
                            if (!_options.ConvertStructsToClasses || mp.IsCppPointer || mp.ParamModifier == "ref"
                                || !_symbols.IsKnownStruct(mp.CSharpType, currentClass))
                                allStructVal = false;
                            else
                            {
                                if (commonStructType == null) commonStructType = mp.CSharpType;
                            }
                        }

                        if (allRef && !arg.StartsWith("ref ") && !arg.StartsWith("out "))
                        {
                            string stripped = Regex.Replace(arg, @"^&\s*", "").Trim();
                            if (Regex.IsMatch(stripped, @"^[A-Za-z_]\w*(?:\.[A-Za-z_]\w*|\[\s*[^\]]+\s*\])*$")
                                && stripped != "null" && stripped != "NULL" && stripped != "nullptr"
                                && stripped != "true" && stripped != "false" && stripped != "this")
                            {
                                rawArgs[ai] = "ref " + stripped;
                                anyChanged = true;
                            }
                        }
                        else if (allCppPtr && !string.IsNullOrEmpty(commonElemType))
                        {
                            if (arg == "0" || arg == "NULL" || arg == "nullptr" || arg == "null")
                            {
                                rawArgs[ai] = "default(CppPointer<" + commonElemType + ">)";
                                anyChanged = true;
                            }
                            else if (arg.StartsWith("&") && !arg.StartsWith("&&"))
                            {
                                string inner = arg.Substring(1).Trim();
                                if (!Regex.IsMatch(inner, @"^.*\[\s*0\s*\]$") && !inner.StartsWith("CppPointer<"))
                                {
                                    rawArgs[ai] = "CppPointer<" + commonElemType + ">.FromObject(" + inner + ")";
                                    anyChanged = true;
                                }
                            }
                            else
                            {
                                LocalVarInfo aInfo = null;
                                if (locals != null && locals.TryGetValue(arg, out aInfo) && !aInfo.IsCppPointer && !aInfo.CSharpType.EndsWith("[]"))
                                {
                                    rawArgs[ai] = "CppPointer<" + commonElemType + ">.FromObject(" + arg + ")";
                                    anyChanged = true;
                                }
                            }
                        }
                        else if (allIntegral && !string.IsNullOrEmpty(commonIntType))
                        {
                            string casted = CastUnscopedEnumIfNeeded(arg, commonIntType);
                            if (casted != arg)
                            {
                                rawArgs[ai] = casted;
                                anyChanged = true;
                            }
                        }
                        else if (allStructVal && ShouldWrapStructClone(arg, arg))
                        {
                            LocalVarInfo aInfo = null;
                            if (locals != null && locals.TryGetValue(arg, out aInfo) && aInfo.CSharpType == commonStructType && !aInfo.IsCppPointer)
                            {
                                rawArgs[ai] = "(" + arg + " != null ? " + arg + ".Clone() : null)";
                                anyChanged = true;
                            }
                        }
                    }

                    if (anyChanged)
                    {
                        string newArgs = string.Join(", ", rawArgs);
                        s = s.Substring(0, openParen + 1) + newArgs + s.Substring(closeParen);
                    }
                }

                searchPos = openParen + 1;
            }
            return s;
        }

        private string CastUnscopedEnumIfNeeded(string expr, string targetIntType)
        {
            if (string.IsNullOrWhiteSpace(expr)) return expr;
            string t = expr.Trim();
            if (_symbols.UnscopedEnumMembers.ContainsKey(t))
                return "(" + targetIntType + ")" + _symbols.UnscopedEnumMembers[t];

            int dot = t.LastIndexOf('.');
            if (dot > 0)
            {
                string enumPrefix = t.Substring(0, dot);
                string member = t.Substring(dot + 1);
                string qual;
                if (_symbols.UnscopedEnumMembers.TryGetValue(member, out qual) && string.Equals(qual, t, StringComparison.Ordinal))
                    return "(" + targetIntType + ")" + t;
                if (_symbols.EnumNames.Contains(enumPrefix))
                    return "(" + targetIntType + ")" + t;
            }
            return expr;
        }

        private static bool IsIntegralNumericCSharpType(string csType)
        {
            switch (csType)
            {
                case "int":
                case "uint":
                case "long":
                case "ulong":
                case "short":
                case "ushort":
                case "byte":
                case "sbyte":
                    return true;
                default:
                    return false;
            }
        }

        private static bool ShouldWrapStructClone(string rawRhs, string translatedRhs)
        {
            if (string.IsNullOrWhiteSpace(translatedRhs)) return false;
            string t = translatedRhs.Trim();
            if (t == "null" || t == "0" || t.StartsWith("new ") || t.StartsWith("default(")
                || t.EndsWith(".Clone()") || t.Contains(".GetRow()"))
                return false;
            return Regex.IsMatch(t, @"^[A-Za-z_]\w*(?:\.[A-Za-z_]\w*|\[\s*[^\]]+\s*\])*$");
        }

        private string ResolveSizeOf(string rawTarget, CppClassModel currentClass, ScopedLocalsView locals)
        {
            if (string.IsNullOrWhiteSpace(rawTarget)) return "0";
            string target = rawTarget.Trim();
            string leaf = ExtractLeafName(target);

            bool looksLikeMemberExpr = target.Contains("->") || target.Contains(".");
            if (looksLikeMemberExpr || (!CppTypeMapper.IsKnownPrimitiveName(target) && !_symbols.Classes.ContainsKey(target)))
            {
                string charSize = _symbols.FindCharArraySize(leaf, currentClass);
                if (!string.IsNullOrEmpty(charSize))
                    return charSize;
            }

            if (CppTypeMapper.IsKnownPrimitiveName(target)
                || _symbols.Classes.ContainsKey(target)
                || _symbols.Typedefs.ContainsKey(target)
                || _symbols.EnumNames.Contains(target)
                || target.EndsWith("*"))
            {
                string csType = _typeMapper.MapType(target, false, false, currentClass).CSharpType;
                return "CppRuntime.SizeOf<" + csType + ">()";
            }

            string exprCs = target;
            exprCs = Regex.Replace(exprCs, @"\b([A-Za-z_]\w*)\s*->\s*", m =>
            {
                string id = m.Groups[1].Value;
                LocalVarInfo info;
                if (locals != null && locals.TryGetValue(id, out info) && info.IsCppPointer)
                    return id + ".Value.";
                return id + ".";
            });
            exprCs = exprCs.Replace("->", ".");
            return "CppRuntime.SizeOf(" + exprCs + ")";
        }

        private string TranslateInlinePointerCasts(string input, CppClassModel currentClass)
        {
            string s = input;
            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"\(\s*\(\s*(?:const\s+)?([A-Za-z_][\w:<>]*)\s*\*\s*\)\s*([A-Za-z_]\w*(?:(?:\.|->)[A-Za-z_]\w*)*)\s*\)\s*->", m =>
            {
                string rawType = m.Groups[1].Value.Trim();
                string targetExpr = m.Groups[2].Value.Trim();
                string csType = _typeMapper.MapType(rawType, false, false, currentClass).CSharpType;
                if (_symbols.IsKnownStruct(csType, currentClass))
                    return "CppPointer<" + csType + ">.FromObject(" + targetExpr + ").Value.";
                return "((" + csType + ")" + targetExpr + ").";
            });

            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"\(\s*(?:const\s+)?([A-Za-z_][\w:<>]*)\s*\*\s*\)\s*(?:&\s*)?([A-Za-z_]\w*(?:(?:\.|->)[A-Za-z_]\w*)*)", m =>
            {
                string rawType = m.Groups[1].Value.Trim();
                string targetExpr = m.Groups[2].Value.Trim();
                if (rawType == "void") return "(object)" + targetExpr;
                if (rawType == "char" || rawType == "wchar_t" || rawType == "TCHAR")
                    return "Convert.ToString(" + targetExpr + ")";
                string csType = _typeMapper.MapType(rawType, false, false, currentClass).CSharpType;
                if (_symbols.IsKnownStruct(csType, currentClass))
                    return "CppPointer<" + csType + ">.FromObject(" + targetExpr + ")";
                return "((" + csType + ")" + targetExpr + ")";
            });

            return s;
        }

        private string TranslateCppNamedCasts(string input, CppClassModel currentClass)
        {
            string s = input;
            var castRegex = new Regex(@"\b(static_cast|const_cast|reinterpret_cast|dynamic_cast)\s*<([^>]+)>\s*\(");
            int guard = 0;
            while (guard++ < 32)
            {
                Match m = castRegex.Match(s);
                if (!m.Success) break;

                int openParen = m.Index + m.Length - 1;
                int closeParen = CppTextUtils.FindMatchingDelimiter(s, openParen, '(', ')');
                if (closeParen < 0) break;

                string castKind = m.Groups[1].Value;
                string rawTargetType = m.Groups[2].Value.Trim();
                string innerExpr = s.Substring(openParen + 1, closeParen - openParen - 1);
                string csType = _typeMapper.MapType(rawTargetType, false, false, currentClass).CSharpType;

                string replacement = castKind == "dynamic_cast"
                    ? "((" + innerExpr + ") as " + csType + ")"
                    : "((" + csType + ")(" + innerExpr + "))";

                s = s.Substring(0, m.Index) + replacement + s.Substring(closeParen + 1);
            }
            return s;
        }

        private string TranslateStreamOutputCore(string line, CppClassModel currentClass, ScopedLocalsView locals, ref int todoCount)
        {
            bool isErr = line.Contains("cerr");
            string rest = Regex.Replace(line, @"^(?:std::)?(cout|cerr)\s*<<", "").Trim().TrimEnd(';');
            var parts = SplitStreamPartsOutsideStrings(rest);
            var items = new List<string>();
            for (int i = 0; i < parts.Count; i++)
            {
                string p = parts[i].Trim();
                bool isLast = (i == parts.Count - 1);
                if (p == "std::endl" || p == "endl")
                {
                    if (!isLast)
                        items.Add("Environment.NewLine");
                    continue;
                }
                if (!string.IsNullOrEmpty(p))
                    items.Add(TranslateExpressionCore(p, currentClass, locals, ref todoCount));
            }

            bool endsWithNewLine = parts.Count > 0 && (parts[parts.Count - 1].Trim() == "endl" || parts[parts.Count - 1].Trim() == "std::endl");
            string writer = isErr ? "Console.Error" : "Console";
            string method = endsWithNewLine ? "WriteLine" : "Write";
            if (items.Count == 0)
                return writer + "." + method + "();";
            if (items.Count == 1)
                return writer + "." + method + "(" + items[0] + ");";
            return writer + "." + method + "(string.Concat(" + string.Join(", ", items) + "));";
        }

        private static List<string> SplitStreamPartsOutsideStrings(string text)
        {
            var result = new List<string>();
            if (string.IsNullOrEmpty(text)) return result;
            bool inStr = false, inChar = false;
            int paren = 0;
            int start = 0;
            for (int i = 0; i < text.Length - 1; i++)
            {
                char c = text[i];
                if (inStr) { if (c == '\\') i++; else if (c == '"') inStr = false; continue; }
                if (inChar) { if (c == '\\') i++; else if (c == '\'') inChar = false; continue; }
                if (c == '"') { inStr = true; continue; }
                if (c == '\'') { inChar = true; continue; }
                if (c == '(') paren++;
                else if (c == ')' && paren > 0) paren--;
                else if (paren == 0 && c == '<' && text[i + 1] == '<')
                {
                    result.Add(text.Substring(start, i - start));
                    i++;
                    start = i + 1;
                }
            }
            if (start <= text.Length)
                result.Add(text.Substring(start));
            return result;
        }

        private bool IsKnownStringVar(string rawExpr, ScopedLocalsView locals)
        {
            if (string.IsNullOrWhiteSpace(rawExpr)) return false;
            string clean = rawExpr.Replace("->", ".").Trim();
            LocalVarInfo info;
            if (locals != null && locals.TryGetValue(clean, out info))
                return info.IsString;
            string gvType;
            if (_symbols.GlobalVariableTypes.TryGetValue(clean, out gvType))
                return _typeMapper.MapType(gvType, false, false, null).IsString;
            return false;
        }

        private string TranslateCStyleAndWin32Casts(string input, CppClassModel currentClass)
        {
            string s = input;
            // Strip elaborated struct/class/enum inside casts
            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"\(\s*(const\s+)?(?:struct|class|enum)\s+", m => "(" + (m.Groups[1].Success ? m.Groups[1].Value : ""));
            // String casts spanning across string literals: (CString)"..." -> Convert.ToString("...") or (LPCTSTR)expr -> Convert.ToString(expr)
            s = Regex.Replace(s, @"\(\s*(?:CString[AW]?|LPCTSTR|LPCSTR|LPSTR|LPTSTR|LPCWSTR|LPWSTR)\s*\)\s*(""(?:\\.|[^""])*""|[A-Za-z_]\w*(?:(?:\.|->)[A-Za-z_]\w*)*(?:\s*\([^()]*\))?)", m =>
            {
                if (CppTextUtils.IsInsideCommentOrString(s, m.Index)) return m.Value;
                return "Convert.ToString(" + m.Groups[1].Value.Trim() + ")";
            });
            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"\(\s*(?:DWORD|UINT|ULONG)\s*\)", m => "(uint)");
            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"\(\s*(?:LONG|INT)\s*\)", m => "(int)");
            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"\(\s*WORD\s*\)", m => "(ushort)");
            s = CppTextUtils.ReplaceOutsideStringsAndComments(s, @"\(\s*BYTE\s*\)", m => "(byte)");
            return s;
        }

        private string TranslateAggregateBraceInitializer(string csType, string rawBraced, CppClassModel currentClass, ScopedLocalsView locals, ref int todoCount)
        {
            string inner = rawBraced.Substring(1, rawBraced.Length - 2).Trim();
            if (string.IsNullOrEmpty(inner))
                return "new " + csType + "()";

            var parts = CppTextUtils.SplitTopLevel(inner, ',', false);
            var argsCs = new List<string>();
            foreach (var p in parts)
                argsCs.Add(TranslateExpressionCore(p.Trim(), currentClass, locals, ref todoCount));

            CppClassModel structCls;
            if (_symbols.Classes.TryGetValue(csType, out structCls) && structCls != null)
            {
                bool hasMatchingCtor = false;
                foreach (var m in structCls.Methods)
                {
                    if (m.IsConstructor && m.Parameters.Count == argsCs.Count) { hasMatchingCtor = true; break; }
                }
                if (!hasMatchingCtor)
                {
                    var instanceFields = new List<CppFieldModel>();
                    foreach (var f in structCls.Fields)
                        if (!f.IsStatic) instanceFields.Add(f);
                    if (instanceFields.Count >= argsCs.Count)
                    {
                        var inits = new List<string>();
                        for (int i = 0; i < argsCs.Count; i++)
                            inits.Add(CppTextUtils.SanitizeIdentifier(instanceFields[i].Name) + " = " + argsCs[i]);
                        return "new " + csType + " { " + string.Join(", ", inits) + " }";
                    }
                }
            }

            return "new " + csType + "(" + string.Join(", ", argsCs) + ")";
        }

        private string ResolveAssignedMemberType(string rawLhs, CppClassModel currentClass, ScopedLocalsView locals)
        {
            if (string.IsNullOrWhiteSpace(rawLhs)) return string.Empty;
            string clean = rawLhs.Replace("->", ".").Trim();
            int dot = clean.LastIndexOf('.');
            if (dot <= 0) return string.Empty;

            string objName = clean.Substring(0, dot).Trim();
            string fieldName = clean.Substring(dot + 1).Trim();
            LocalVarInfo objInfo;
            if (locals == null || !locals.TryGetValue(objName, out objInfo)) return string.Empty;

            string clsName = objInfo.IsCppPointer ? objInfo.PointedElementType : objInfo.CSharpType;
            if (clsName == "STARTUPINFO")
            {
                if (fieldName == "cb" || fieldName == "wShowWindow" || fieldName == "cbReserved2") return "int";
                if (fieldName == "dwX" || fieldName == "dwY" || fieldName == "dwXSize" || fieldName == "dwYSize"
                    || fieldName == "dwXCountChars" || fieldName == "dwYCountChars" || fieldName == "dwFillAttribute" || fieldName == "dwFlags") return "uint";
                if (fieldName == "hStdInput" || fieldName == "hStdOutput" || fieldName == "hStdError") return "IntPtr";
            }
            if (clsName == "PROCESS_INFORMATION")
            {
                if (fieldName == "hProcess" || fieldName == "hThread") return "IntPtr";
                if (fieldName == "dwProcessId" || fieldName == "dwThreadId") return "uint";
            }
            if (clsName == "COORD")
                return "short";

            CppClassModel cls;
            if (_symbols.Classes.TryGetValue(clsName, out cls))
            {
                foreach (var f in cls.Fields)
                    if (string.Equals(f.Name, fieldName, StringComparison.Ordinal))
                        return _typeMapper.MapType(f.CppType, false, false, cls).CSharpType;
            }
            return string.Empty;
        }

        private string RewriteBooleanConditions(string input, CppClassModel currentClass, ScopedLocalsView locals)
        {
            if (string.IsNullOrEmpty(input)) return input;
            string s = input;
            var rx = new Regex(@"\b(else\s+if|if|while)\s*\(");
            int pos = 0;
            int guard = 0;
            while (guard++ < 32 && pos < s.Length)
            {
                Match m = rx.Match(s, pos);
                if (!m.Success) break;
                if (CppTextUtils.IsInsideCommentOrString(s, m.Index)) { pos = m.Index + m.Length; continue; }
                int openP = m.Index + m.Length - 1;
                int closeP = CppTextUtils.FindMatchingDelimiter(s, openP, '(', ')');
                if (closeP < 0) { pos = m.Index + m.Length; continue; }

                string cond = s.Substring(openP + 1, closeP - openP - 1);
                string newCond = RewriteConditionClause(cond, currentClass, locals);
                if (!string.Equals(newCond, cond, StringComparison.Ordinal))
                {
                    s = s.Substring(0, openP + 1) + newCond + s.Substring(closeP);
                    pos = openP + 1 + newCond.Length + 1;
                }
                else
                {
                    pos = closeP + 1;
                }
            }
            return s;
        }

        private string RewriteConditionClause(string clause, CppClassModel currentClass, ScopedLocalsView locals)
        {
            string t = clause.Trim();
            if (string.IsNullOrEmpty(t)) return clause;

            // Split top-level || then &&
            var orParts = SplitLogicalTopLevel(t, "||");
            if (orParts.Count > 1)
            {
                for (int i = 0; i < orParts.Count; i++)
                    orParts[i] = RewriteConditionClause(orParts[i], currentClass, locals);
                return string.Join(" || ", orParts);
            }

            var andParts = SplitLogicalTopLevel(t, "&&");
            if (andParts.Count > 1)
            {
                for (int i = 0; i < andParts.Count; i++)
                    andParts[i] = RewriteConditionClause(andParts[i], currentClass, locals);
                return string.Join(" && ", andParts);
            }

            bool neg = false;
            string inner = t;
            if (inner.StartsWith("!"))
            {
                string rest = inner.Substring(1).Trim();
                if (rest.StartsWith("(") && rest.EndsWith(")") && CppTextUtils.FindMatchingDelimiter(rest, 0, '(', ')') == rest.Length - 1)
                    return "!(" + RewriteConditionClause(rest.Substring(1, rest.Length - 2), currentClass, locals) + ")";
                neg = true;
                inner = rest;
            }
            else if (inner.StartsWith("(") && inner.EndsWith(")") && CppTextUtils.FindMatchingDelimiter(inner, 0, '(', ')') == inner.Length - 1)
            {
                return "(" + RewriteConditionClause(inner.Substring(1, inner.Length - 2), currentClass, locals) + ")";
            }

            // Assignment in condition: if (i = expr) -> if ((i = ...) != 0)
            Match assignCond = Regex.Match(inner, @"^([A-Za-z_]\w*(?:\.[A-Za-z_]\w*)*)\s*=\s*(?!=)(.+)$");
            if (assignCond.Success)
            {
                string lhsVar = assignCond.Groups[1].Value.Trim();
                string rawRhs = assignCond.Groups[2].Value.Trim();
                string rhsBool = RewriteConditionClause(rawRhs, currentClass, locals);
                LocalVarInfo lhsInfo = null;
                if (locals != null) locals.TryGetValue(lhsVar, out lhsInfo);
                if (lhsInfo != null && IsIntegralNumericCSharpType(lhsInfo.CSharpType))
                {
                    if (Regex.IsMatch(rhsBool, @"(==|!=|<=|>=|&&|\|\||!)") || rhsBool == "true" || rhsBool == "false")
                        return "((" + lhsVar + " = ((" + rhsBool + ") ? 1 : 0)) " + (neg ? "== 0)" : "!= 0)");
                    return "((" + lhsVar + " = " + rhsBool + ") " + (neg ? "== 0)" : "!= 0)");
                }
            }

            // Integer literal used as boolean operand inside && / ||
            if (Regex.IsMatch(inner, @"^-?\d+$"))
                return "(" + inner + (neg ? " == 0)" : " != 0)");

            // Bitwise & truthiness: if (flags & FLAG) -> if ((flags & FLAG) != 0)
            if (Regex.IsMatch(inner, @"\w\s*&\s*\w") && !inner.Contains("&&") && !Regex.IsMatch(inner, @"(==|!=|<=|>=|<|>)"))
                return "((" + inner + ") " + (neg ? "== 0)" : "!= 0)");

            // CppRuntime.ChDir(...) truthiness
            if (Regex.IsMatch(inner, @"^CppRuntime\.ChDir\s*\(.*\)$"))
                return inner + (neg ? " == 0" : " != 0");

            // Identifier / member chain truthiness (locals + global variables from ProjectSymbolTable)
            if (Regex.IsMatch(inner, @"^[A-Za-z_]\w*(?:\.[A-Za-z_]\w*)*$"))
            {
                if (IsKnownStringVar(inner, locals))
                    return (neg ? "" : "!") + "string.IsNullOrEmpty(" + inner + ")";

                LocalVarInfo info = null;
                if (locals != null && locals.TryGetValue(inner, out info) && info != null)
                {
                    if (info.IsCppPointer)
                        return neg ? (inner + ".IsNull") : ("!" + inner + ".IsNull");
                    if (info.IsReferenceType && info.CSharpType != "bool")
                        return inner + (neg ? " == null" : " != null");
                    if (IsIntegralNumericCSharpType(info.CSharpType))
                        return inner + (neg ? " == 0" : " != 0");
                }

                string gvType;
                if (_symbols.GlobalVariableTypes.TryGetValue(inner, out gvType))
                {
                    var gvMapped = _typeMapper.MapType(gvType, false, false, null);
                    if (gvMapped.IsCppPointer)
                        return neg ? (inner + ".IsNull") : ("!" + inner + ".IsNull");
                    if (!CppTypeMapper.IsPrimitiveOrValueType(gvMapped.CSharpType) && gvMapped.CSharpType != "bool")
                        return inner + (neg ? " == null" : " != null");
                    if (IsIntegralNumericCSharpType(gvMapped.CSharpType))
                        return inner + (neg ? " == 0" : " != 0");
                }
            }

            return clause.Trim();
        }

        private static List<string> SplitLogicalTopLevel(string text, string op)
        {
            var list = new List<string>();
            int paren = 0, bracket = 0;
            bool inStr = false, inChar = false;
            int start = 0;
            for (int i = 0; i < text.Length - 1; i++)
            {
                char c = text[i];
                if (inStr) { if (c == '\\') i++; else if (c == '"') inStr = false; continue; }
                if (inChar) { if (c == '\\') i++; else if (c == '\'') inChar = false; continue; }
                if (c == '"') { inStr = true; continue; }
                if (c == '\'') { inChar = true; continue; }
                if (c == '(') paren++;
                else if (c == ')' && paren > 0) paren--;
                else if (c == '[') bracket++;
                else if (c == ']' && bracket > 0) bracket--;
                else if (paren == 0 && bracket == 0 && text[i] == op[0] && text[i + 1] == op[1])
                {
                    list.Add(text.Substring(start, i - start));
                    i++;
                    start = i + 1;
                }
            }
            list.Add(text.Substring(start));
            return list;
        }

        private static bool LooksLikeBooleanComparison(string expr)
        {
            if (string.IsNullOrWhiteSpace(expr)) return false;
            return Regex.IsMatch(expr, @"(==|!=|<=|>=|&&|\|\|)");
        }

        private static string ExtractLeafName(string expr)
        {
            if (string.IsNullOrWhiteSpace(expr)) return string.Empty;
            string[] parts = expr.Split(new[] { "->", "." }, StringSplitOptions.RemoveEmptyEntries);
            return parts.Length > 0 ? parts[parts.Length - 1].Trim() : expr.Trim();
        }

        private static string EnsureFloatLiteralSuffix(string expr)
        {
            if (string.IsNullOrWhiteSpace(expr)) return expr;
            string t = expr.Trim();
            if (Regex.IsMatch(t, @"^[+-]?\d+\.\d*(?:[eE][+-]?\d+)?$"))
                return t + "f";
            return expr;
        }

        public static string TranslateGuidInitializer(string expr)
        {
            if (string.IsNullOrWhiteSpace(expr)) return "Guid.Empty";
            string t = expr.Trim();
            if (!t.StartsWith("{") || !t.EndsWith("}")) return expr;

            string inner = t.Substring(1, t.Length - 2).Trim();
            if (string.IsNullOrEmpty(inner) || inner == "0") return "Guid.Empty";

            var parts = CppTextUtils.SplitTopLevel(inner, ',', false);
            if (parts.Count == 4)
            {
                string bytesBlock = parts[3].Trim();
                if (bytesBlock.StartsWith("{") && bytesBlock.EndsWith("}"))
                {
                    string bytesInner = bytesBlock.Substring(1, bytesBlock.Length - 2).Trim();
                    var byteParts = CppTextUtils.SplitTopLevel(bytesInner, ',', false);
                    if (byteParts.Count == 8)
                    {
                        return BuildNewGuidExpr(parts[0], parts[1], parts[2], byteParts);
                    }
                }
            }
            else if (parts.Count == 11)
            {
                var byteParts = new List<string>();
                for (int i = 3; i < 11; i++) byteParts.Add(parts[i]);
                return BuildNewGuidExpr(parts[0], parts[1], parts[2], byteParts);
            }

            return expr;
        }

        private static string BuildNewGuidExpr(string d1Raw, string d2Raw, string d3Raw, List<string> byteParts)
        {
            string d1 = FormatUncheckedIntArg(d1Raw.Trim(), "int");
            string d2 = FormatUncheckedIntArg(d2Raw.Trim(), "short");
            string d3 = FormatUncheckedIntArg(d3Raw.Trim(), "short");
            var args = new List<string> { d1, d2, d3 };
            foreach (var bp in byteParts)
            {
                string b = bp.Trim();
                if (Regex.IsMatch(b, @"^(?:0x[0-9A-Fa-f]{1,2}|\d{1,3})$"))
                    args.Add(b);
                else
                    args.Add("unchecked((byte)(" + b + "))");
            }
            return "new Guid(" + string.Join(", ", args) + ")";
        }

        private static string FormatUncheckedIntArg(string rawArg, string targetType)
        {
            if (targetType == "int" && rawArg.StartsWith("unchecked((int)", StringComparison.Ordinal))
                return rawArg;
            return "unchecked((" + targetType + ")(" + rawArg + "))";
        }

        private static bool IsControlKeyword(string word)
        {
            switch (word)
            {
                case "return":
                case "if":
                case "else":
                case "for":
                case "while":
                case "do":
                case "switch":
                case "case":
                case "throw":
                case "delete":
                case "new":
                case "sizeof":
                case "goto":
                case "break":
                case "continue":
                case "struct":
                case "class":
                case "enum":
                case "typedef":
                case "using":
                    return true;
                default:
                    return false;
            }
        }

        private static bool IsCompileTimeLiteral(string expr)
        {
            if (string.IsNullOrWhiteSpace(expr)) return false;
            string t = expr.Trim();
            if (t == "true" || t == "false") return true;
            if (t.StartsWith("\"") && t.EndsWith("\"")) return true;
            if (t.StartsWith("'") && t.EndsWith("'")) return true;
            return Regex.IsMatch(t, @"^[+-]?(?:0x[0-9A-Fa-f]+|\d+(?:\.\d+)?(?:[eE][+-]?\d+)?)[fFdDlLuU]*$");
        }
    }
}
