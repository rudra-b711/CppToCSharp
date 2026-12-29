using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using CppToCSharpConverter.Models;

namespace CppToCSharpConverter.Core
{
    public class CppImplementationParser
    {
        private static readonly Regex MfcMessageMapRegex = new Regex(@"BEGIN_MESSAGE_MAP\s*\([^)]*\)[\s\S]*?END_MESSAGE_MAP\s*\(\s*\)\s*;?", RegexOptions.Compiled);
        private static readonly Regex MfcImplMacroRegex = new Regex(@"^\s*(?:IMPLEMENT_DYNAMIC|IMPLEMENT_DYNCREATE|IMPLEMENT_SERIAL|IMPLEMENT_OLECREATE)\s*\([^)]*\)\s*;?", RegexOptions.Compiled | RegexOptions.Multiline);
        private static readonly Regex LocalStructStartRegex = new Regex(@"\b(struct|class)\s+([A-Za-z_]\w*)\s*\{", RegexOptions.Compiled);
        private static readonly Regex LocalEnumStartRegex = new Regex(@"\benum(?:\s+(?:class|struct))?\s+([A-Za-z_]\w*)\s*(?::\s*([^{;]+))?\s*\{", RegexOptions.Compiled);

        public void ParseImplementation(string rawCode, CppSourceUnit unit)
        {
            ParseImplementation(rawCode, unit, null, null);
        }

        public void ParseImplementation(string rawCode, CppSourceUnit unit, IEnumerable<string> knownDefinedSymbols, IEnumerable<CppMacroDefine> knownMacros = null)
        {
            if (string.IsNullOrWhiteSpace(rawCode) || unit == null) return;

            string normalized = CppTextUtils.NormalizeLineEndings(rawCode);
            if (string.IsNullOrEmpty(unit.FileHeaderComment))
                unit.FileHeaderComment = CppTextUtils.ExtractLeadingBlockComment(normalized);

            var seeds = new List<string>(unit.PreprocessorSymbols);
            if (knownDefinedSymbols != null) seeds.AddRange(knownDefinedSymbols);

            var macroSeeds = new List<CppMacroDefine>(unit.Macros);
            if (knownMacros != null) macroSeeds.AddRange(knownMacros);

            HashSet<string> defined;
            string cleaned = CppPreprocessor.Preprocess(normalized, unit, false, seeds, macroSeeds, out defined);
            // Strip MFC BEGIN_MESSAGE_MAP ... END_MESSAGE_MAP and IMPLEMENT_* blocks so they don't merge into the next method
            cleaned = MfcMessageMapRegex.Replace(cleaned, string.Empty);
            cleaned = MfcImplMacroRegex.Replace(cleaned, string.Empty);

            int pos = 0;
            int len = cleaned.Length;

            while (pos < len)
            {
                pos = SkipTrivia(cleaned, pos);
                if (pos >= len) break;

                // Handle namespace { ... }
                if (MatchesKeywordAt(cleaned, pos, "namespace"))
                {
                    int brace = FindCharOutsideStringsAndComments(cleaned, pos, '{');
                    if (brace > pos)
                    {
                        int closeBrace = CppTextUtils.FindMatchingDelimiter(cleaned, brace, '{', '}');
                        if (closeBrace > brace)
                        {
                            string inner = cleaned.Substring(brace + 1, closeBrace - brace - 1);
                            ParseImplementation(inner, unit);
                            pos = closeBrace + 1;
                            continue;
                        }
                    }
                }

                // Handle extern "C" { ... }
                if (MatchesKeywordAt(cleaned, pos, "extern"))
                {
                    int brace = FindCharOutsideStringsAndComments(cleaned, pos, '{');
                    int semi = FindCharOutsideStringsAndComments(cleaned, pos, ';');
                    if (brace > pos && (semi < 0 || brace < semi))
                    {
                        int closeBrace = CppTextUtils.FindMatchingDelimiter(cleaned, brace, '{', '}');
                        if (closeBrace > brace)
                        {
                            string inner = cleaned.Substring(brace + 1, closeBrace - brace - 1);
                            ParseImplementation(inner, unit);
                            pos = closeBrace + 1;
                            continue;
                        }
                    }
                }

                int delimIdx = CppHeaderParser.FindNextTopLevelStatementDelimiter(cleaned, pos);
                if (delimIdx < 0) break;

                char delim = cleaned[delimIdx];
                string headerRaw = cleaned.Substring(pos, delimIdx - pos);
                string headerNoComments = CppTypeMapper.NormalizeSpaces(CppTextUtils.StripComments(headerRaw, false));

                if (delim == '{')
                {
                    int closeBrace = CppTextUtils.FindMatchingDelimiter(cleaned, delimIdx, '{', '}');
                    if (closeBrace < 0) break;

                    string body = cleaned.Substring(delimIdx + 1, closeBrace - delimIdx - 1);

                    if (Regex.IsMatch(headerNoComments, @"^(?:template\s*<[^>]*>\s*)?(class|struct|enum)\b"))
                    {
                        var headerParser = new CppHeaderParser();
                        headerParser.ParseHeader(headerRaw + "{" + body + "};", unit);
                        pos = closeBrace + 1;
                        continue;
                    }

                    var method = CppHeaderParser.TryParseMethodHeader(headerNoComments, string.Empty, "public", !headerNoComments.Contains("::"));
                    if (method != null)
                    {
                        method.RawBody = body;
                        method.HasBody = true;
                        AttachMethodToUnit(method, unit);
                    }

                    pos = closeBrace + 1;
                }
                else
                {
                    TryParseStaticMemberOrGlobal(headerNoComments, unit);
                    pos = delimIdx + 1;
                }
            }

            // Post-pass 1: Hoist local struct/class definitions out of all method bodies (invalid inside C# methods!)
            HoistAllLocalStructs(unit);

            // Post-pass 2: Detect pointer fields allocated as arrays via "field = new Type[size]"
            DetectArrayAllocatedPointerFields(unit);
        }

        private void HoistAllLocalStructs(CppSourceUnit unit)
        {
            var headerParser = new CppHeaderParser();

            foreach (var cls in unit.Classes)
            {
                foreach (var m in cls.Methods)
                {
                    if (m.HasBody && !string.IsNullOrWhiteSpace(m.RawBody))
                    {
                        m.RawBody = HoistLocalStructsFromBody(m.RawBody, cls.NestedTypes, headerParser);
                        m.RawBody = HoistLocalEnumsFromBody(m.RawBody, cls.NestedEnums);
                    }
                }
            }

            foreach (var fn in unit.FreeFunctions)
            {
                if (fn.HasBody && !string.IsNullOrWhiteSpace(fn.RawBody))
                {
                    fn.RawBody = HoistLocalStructsFromBody(fn.RawBody, unit.HoistedStructs, headerParser);
                    fn.RawBody = HoistLocalEnumsFromBody(fn.RawBody, unit.Enums);
                }
            }
        }

        private string HoistLocalEnumsFromBody(string rawBody, List<CppEnumModel> targetEnums)
        {
            if (string.IsNullOrEmpty(rawBody)) return rawBody;

            string body = rawBody;
            int searchPos = 0;
            int guard = 0;
            while (guard++ < 32 && searchPos < body.Length)
            {
                Match m = LocalEnumStartRegex.Match(body, searchPos);
                if (!m.Success) break;
                if (CppTextUtils.IsInsideCommentOrString(body, m.Index))
                {
                    searchPos = m.Index + m.Length;
                    continue;
                }

                int openBrace = m.Index + m.Length - 1;
                int closeBrace = CppTextUtils.FindMatchingDelimiter(body, openBrace, '{', '}');
                if (closeBrace < 0)
                {
                    searchPos = m.Index + m.Length;
                    continue;
                }

                string enumName = m.Groups[1].Value.Trim();
                string underlying = m.Groups[2].Success ? m.Groups[2].Value.Trim() : string.Empty;
                string enumBody = body.Substring(openBrace + 1, closeBrace - openBrace - 1);

                var en = new CppEnumModel
                {
                    Name = enumName,
                    UnderlyingType = underlying,
                    Access = "public"
                };
                foreach (var p in CppTextUtils.SplitTopLevel(enumBody, ',', false))
                {
                    string item = p.Trim();
                    if (string.IsNullOrEmpty(item)) continue;
                    int eq = item.IndexOf('=');
                    if (eq > 0)
                        en.Members.Add(new CppEnumMember { Name = item.Substring(0, eq).Trim(), Value = item.Substring(eq + 1).Trim() });
                    else
                        en.Members.Add(new CppEnumMember { Name = item, Value = string.Empty });
                }

                bool exists = false;
                foreach (var existing in targetEnums)
                {
                    if (string.Equals(existing.Name, enumName, StringComparison.Ordinal))
                    {
                        exists = true;
                        break;
                    }
                }
                if (!exists)
                    targetEnums.Add(en);

                int afterEnd = closeBrace + 1;
                int semiIdx = body.IndexOf(';', afterEnd);
                if (semiIdx >= 0 && semiIdx <= afterEnd + 20 && string.IsNullOrWhiteSpace(body.Substring(afterEnd, semiIdx - afterEnd)))
                    afterEnd = semiIdx + 1;

                body = body.Substring(0, m.Index) + body.Substring(afterEnd);
                searchPos = m.Index;
            }
            return body;
        }

        private string HoistLocalStructsFromBody(string rawBody, List<CppClassModel> targetContainer, CppHeaderParser headerParser)
        {
            if (string.IsNullOrEmpty(rawBody)) return rawBody;

            string body = rawBody;
            int searchPos = 0;
            int guard = 0;

            while (guard++ < 64 && searchPos < body.Length)
            {
                Match m = LocalStructStartRegex.Match(body, searchPos);
                if (!m.Success) break;

                // Ensure this match is not inside a comment or string literal
                if (CppTextUtils.IsInsideCommentOrString(body, m.Index))
                {
                    searchPos = m.Index + m.Length;
                    continue;
                }

                int openBrace = m.Index + m.Length - 1;
                int closeBrace = CppTextUtils.FindMatchingDelimiter(body, openBrace, '{', '}');
                if (closeBrace < 0)
                {
                    searchPos = m.Index + m.Length;
                    continue;
                }

                string structName = m.Groups[2].Value.Trim();
                string structInnerBody = body.Substring(openBrace + 1, closeBrace - openBrace - 1);

                // Parse and register into targetContainer (deduplicated by struct name)
                var parsedStruct = headerParser.ParseInlineStruct(structName, structInnerBody);
                bool exists = false;
                foreach (var existing in targetContainer)
                {
                    if (string.Equals(existing.Name, structName, StringComparison.Ordinal))
                    {
                        exists = true;
                        break;
                    }
                }
                if (!exists)
                {
                    targetContainer.Add(parsedStruct);
                }

                // Consume trailing optional variable declarator(s) and semicolon after '}'
                int afterEnd = closeBrace + 1;
                string trailingDecl = string.Empty;
                int semiIdx = body.IndexOf(';', afterEnd);
                int nextNl = body.IndexOf('\n', afterEnd);
                if (semiIdx >= 0 && (nextNl < 0 || semiIdx <= nextNl + 40))
                {
                    string between = body.Substring(afterEnd, semiIdx - afterEnd).Trim();
                    if (string.IsNullOrEmpty(between))
                    {
                        afterEnd = semiIdx + 1;
                    }
                    else if (Regex.IsMatch(between, @"^[*&]?[A-Za-z_]\w*(?:\s*,\s*[*&]?[A-Za-z_]\w*)*$"))
                    {
                        // e.g., struct Foo { ... } myFoo; or struct Foo { ... } a, b; -> keep local declarations
                        var decls = new List<string>();
                        foreach (var v in between.Split(','))
                        {
                            string vt = v.Trim().TrimStart('*', '&').Trim();
                            if (!string.IsNullOrEmpty(vt))
                                decls.Add(structName + " " + vt + ";");
                        }
                        trailingDecl = string.Join(" ", decls);
                        afterEnd = semiIdx + 1;
                    }
                }

                body = body.Substring(0, m.Index) + trailingDecl + body.Substring(afterEnd);
                searchPos = m.Index + trailingDecl.Length;
            }

            return body;
        }

        private void AttachMethodToUnit(CppMethodModel impl, CppSourceUnit unit)
        {
            if (string.IsNullOrEmpty(impl.ClassName))
            {
                CppHeaderParser.AttachFreeFunctionPrototypeOrImpl(impl, unit);
                return;
            }

            CppClassModel targetClass = CppHeaderParser.FindClassInUnit(unit, impl.QualifierPath, impl.ClassName);

            if (targetClass == null)
            {
                targetClass = new CppClassModel
                {
                    Name = impl.ClassName,
                    Access = "public",
                    IsStruct = false
                };
                if (impl.IsConstructor && !string.IsNullOrEmpty(impl.InitializerList))
                {
                    Match baseInit = Regex.Match(impl.InitializerList.Trim(), @"^([A-Za-z_]\w*)\s*\(");
                    if (baseInit.Success && !string.Equals(baseInit.Groups[1].Value, impl.ClassName, StringComparison.Ordinal))
                    {
                        targetClass.BaseClasses.Add(baseInit.Groups[1].Value);
                    }
                }
                unit.Classes.Add(targetClass);
            }

            CppMethodModel matchedProto = CppHeaderParser.FindMatchingMethodPrototype(targetClass, impl);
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
            }
            else
            {
                targetClass.Methods.Add(impl);
            }
        }

        private void TryParseStaticMemberOrGlobal(string stmt, CppSourceUnit unit)
        {
            if (string.IsNullOrWhiteSpace(stmt)) return;
            if (stmt.StartsWith("using ") || stmt.StartsWith("typedef ") || stmt.StartsWith("extern ")) return;
            // Skip MFC debug macro boilerplate: static char THIS_FILE[] = __FILE__;
            if (stmt.Contains("THIS_FILE") && stmt.Contains("__FILE__")) return;

            // Static member definition: Type [Ns::]ClassName::FieldName = value;
            Match staticMem = Regex.Match(stmt, @"^(.+?)\s+((?:[A-Za-z_]\w*::)+)([A-Za-z_]\w*)\s*=\s*(.+)$");
            if (staticMem.Success)
            {
                string qualPath = staticMem.Groups[2].Value.TrimEnd(':').Trim();
                int lastColons = qualPath.LastIndexOf("::", StringComparison.Ordinal);
                string clsName = lastColons >= 0 ? qualPath.Substring(lastColons + 2).Trim() : qualPath;
                string fieldName = staticMem.Groups[3].Value.Trim();
                string initVal = staticMem.Groups[4].Value.Trim();

                var targetCls = CppHeaderParser.FindClassInUnit(unit, qualPath, clsName);
                if (targetCls != null)
                {
                    foreach (var f in targetCls.Fields)
                    {
                        if (string.Equals(f.Name, fieldName, StringComparison.Ordinal))
                        {
                            f.Initializer = initVal;
                            return;
                        }
                    }
                }
                return;
            }

            // Global const
            Match constMatch = Regex.Match(stmt, @"^(?:static\s+)?const(?:expr)?\s+(.+?)\s+([A-Za-z_]\w*)\s*=\s*(.+)$");
            if (constMatch.Success && !stmt.Contains("("))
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

            // Strip storage qualifiers first so subsequent index checks match `clean`
            string clean = Regex.Replace(stmt, @"^(?:(?:static|volatile)\s+)+", "").Trim();
            clean = Regex.Replace(clean, @"^(?:struct|class|enum|union)\s+(?=[A-Za-z_]\w*(?:\s*[*&\s]+[A-Za-z_]))", "").Trim();

            var declarators = CppTextUtils.SplitTopLevel(clean, ',', true);
            if (declarators.Count == 0) return;

            string first = declarators[0].Trim();
            int eqFirst = FindTopLevelEquals(first);
            int openFirst = first.IndexOf('(');
            if (openFirst >= 0 && (eqFirst < 0 || openFirst < eqFirst)) return;

            string lhsFirst = eqFirst > 0 ? first.Substring(0, eqFirst).Trim() : first;
            string rhsFirst = eqFirst > 0 ? first.Substring(eqFirst + 1).Trim() : string.Empty;

            var dimsFirst = new List<string>();
            lhsFirst = Regex.Replace(lhsFirst, @"\[\s*([^\]]*)\s*\]", m =>
            {
                dimsFirst.Add(m.Groups[1].Value.Trim());
                return "";
            }).Trim();

            Match varMatch = Regex.Match(lhsFirst, @"^(.+?)([\s*&]+)([A-Za-z_]\w*)$");
            if (!varMatch.Success) return;

            string baseType = varMatch.Groups[1].Value.Trim();
            string ptrPart = varMatch.Groups[2].Value.Replace(" ", "");
            string firstName = varMatch.Groups[3].Value.Trim();

            if (baseType == "class" || baseType == "struct" || baseType == "enum" || baseType == "return" || baseType == "typedef" || baseType == "using")
                return;

            AddGlobalVariableIfUnique(unit, new CppFieldModel
            {
                Name = firstName,
                CppType = baseType + ptrPart,
                Access = "public",
                IsStatic = true,
                IsPointer = ptrPart.Contains("*"),
                ArrayDimensions = dimsFirst,
                Initializer = rhsFirst
            });

            for (int i = 1; i < declarators.Count; i++)
            {
                string decl = declarators[i].Trim();
                if (string.IsNullOrEmpty(decl)) continue;

                int eq = FindTopLevelEquals(decl);
                string lhs = eq > 0 ? decl.Substring(0, eq).Trim() : decl;
                string rhs = eq > 0 ? decl.Substring(eq + 1).Trim() : string.Empty;

                var dims = new List<string>();
                lhs = Regex.Replace(lhs, @"\[\s*([^\]]*)\s*\]", m =>
                {
                    dims.Add(m.Groups[1].Value.Trim());
                    return "";
                }).Trim();

                string p = string.Empty;
                while (lhs.StartsWith("*") || lhs.StartsWith("&"))
                {
                    p += lhs[0];
                    lhs = lhs.Substring(1).Trim();
                }

                if (Regex.IsMatch(lhs, @"^[A-Za-z_]\w*$"))
                {
                    AddGlobalVariableIfUnique(unit, new CppFieldModel
                    {
                        Name = lhs,
                        CppType = baseType + p,
                        Access = "public",
                        IsStatic = true,
                        IsPointer = p.Contains("*"),
                        ArrayDimensions = dims,
                        Initializer = rhs
                    });
                }
            }
        }

        private static int FindTopLevelEquals(string text)
        {
            int paren = 0, bracket = 0, brace = 0;
            bool inStr = false, inChar = false;
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                char next = (i + 1 < text.Length) ? text[i + 1] : '\0';
                char prev = (i > 0) ? text[i - 1] : '\0';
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
                else if (c == '=' && paren == 0 && bracket == 0 && brace == 0 && next != '=' && prev != '=' && prev != '!' && prev != '<' && prev != '>')
                    return i;
            }
            return -1;
        }

        private static void AddGlobalVariableIfUnique(CppSourceUnit unit, CppFieldModel gv)
        {
            foreach (var existing in unit.GlobalVariables)
            {
                if (string.Equals(existing.Name, gv.Name, StringComparison.Ordinal))
                    return;
            }
            unit.GlobalVariables.Add(gv);
        }

        private void DetectArrayAllocatedPointerFields(CppSourceUnit unit)
        {
            foreach (var cls in unit.Classes)
            {
                foreach (var field in cls.Fields)
                {
                    if (!field.IsPointer) continue;
                    string pattern = @"\b" + Regex.Escape(field.Name) + @"\s*=\s*new\s+[A-Za-z_]\w*\s*\[";
                    string deletePattern = @"\bdelete\s*\[\s*\]\s*" + Regex.Escape(field.Name) + @"\b";
                    foreach (var m in cls.Methods)
                    {
                        if (string.IsNullOrEmpty(m.RawBody)) continue;
                        if (Regex.IsMatch(m.RawBody, pattern) || Regex.IsMatch(m.RawBody, deletePattern))
                        {
                            field.IsAllocatedAsArray = true;
                            break;
                        }
                    }
                }
            }
        }

        private static int SkipTrivia(string text, int pos)
        {
            int len = text.Length;
            while (pos < len)
            {
                char c = text[pos];
                char next = (pos + 1 < len) ? text[pos + 1] : '\0';
                if (char.IsWhiteSpace(c) || c == ';')
                {
                    pos++;
                    continue;
                }
                if (c == '/' && next == '/')
                {
                    pos += 2;
                    while (pos < len && text[pos] != '\n') pos++;
                    continue;
                }
                if (c == '/' && next == '*')
                {
                    pos += 2;
                    while (pos + 1 < len && !(text[pos] == '*' && text[pos + 1] == '/')) pos++;
                    pos = Math.Min(len, pos + 2);
                    continue;
                }
                break;
            }
            return pos;
        }

        private static int FindCharOutsideStringsAndComments(string text, int start, char target)
        {
            bool inStr = false, inChar = false, inLine = false, inBlock = false;
            for (int i = start; i < text.Length; i++)
            {
                char c = text[i];
                char next = (i + 1 < text.Length) ? text[i + 1] : '\0';
                if (inLine) { if (c == '\n') inLine = false; continue; }
                if (inBlock) { if (c == '*' && next == '/') { inBlock = false; i++; } continue; }
                if (inStr) { if (c == '\\') i++; else if (c == '"') inStr = false; continue; }
                if (inChar) { if (c == '\\') i++; else if (c == '\'') inChar = false; continue; }
                if (c == '/' && next == '/') { inLine = true; i++; continue; }
                if (c == '/' && next == '*') { inBlock = true; i++; continue; }
                if (c == '"') { inStr = true; continue; }
                if (c == '\'') { inChar = true; continue; }
                if (c == target) return i;
            }
            return -1;
        }

        private static int FindNextDelimiterOutsideStringsAndComments(string text, int start)
        {
            int paren = 0;
            bool inStr = false, inChar = false, inLine = false, inBlock = false;
            for (int i = start; i < text.Length; i++)
            {
                char c = text[i];
                char next = (i + 1 < text.Length) ? text[i + 1] : '\0';
                if (inLine) { if (c == '\n') inLine = false; continue; }
                if (inBlock) { if (c == '*' && next == '/') { inBlock = false; i++; } continue; }
                if (inStr) { if (c == '\\') i++; else if (c == '"') inStr = false; continue; }
                if (inChar) { if (c == '\\') i++; else if (c == '\'') inChar = false; continue; }
                if (c == '/' && next == '/') { inLine = true; i++; continue; }
                if (c == '/' && next == '*') { inBlock = true; i++; continue; }
                if (c == '"') { inStr = true; continue; }
                if (c == '\'') { inChar = true; continue; }

                if (c == '(') paren++;
                else if (c == ')' && paren > 0) paren--;
                else if (paren == 0 && (c == '{' || c == ';'))
                    return i;
            }
            return -1;
        }

        private static bool MatchesKeywordAt(string text, int pos, string keyword)
        {
            if (pos + keyword.Length > text.Length) return false;
            if (!text.Substring(pos, keyword.Length).Equals(keyword, StringComparison.Ordinal)) return false;
            if (pos + keyword.Length < text.Length && (char.IsLetterOrDigit(text[pos + keyword.Length]) || text[pos + keyword.Length] == '_'))
                return false;
            return true;
        }
    }
}
