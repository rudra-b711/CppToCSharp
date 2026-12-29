using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using CppToCSharpConverter.Models;

namespace CppToCSharpConverter.Core
{
    public class CSharpCodeEmitter
    {
        private readonly ProjectSymbolTable _symbols;
        private readonly ConversionOptions _options;
        private readonly CppTypeMapper _typeMapper;
        private readonly CppExpressionTranslator _translator;
        private string _currentModuleClassName;
        private string _currentConstantOwnerName;
        private HashSet<string> _currentUnitLocalConstants;
        private HashSet<string> _currentUnitLocalVariables;
        private HashSet<string> _currentUnitLocalFreeFunctions;

        public CSharpCodeEmitter(ProjectSymbolTable symbols, ConversionOptions options)
        {
            _symbols = symbols ?? new ProjectSymbolTable();
            _options = options ?? new ConversionOptions();
            _typeMapper = new CppTypeMapper(_symbols, _options);
            _translator = new CppExpressionTranslator(_typeMapper, _symbols, _options);
        }

        public string EmitUnit(CppSourceUnit unit, string targetNamespace, out int totalTodos)
        {
            totalTodos = 0;
            var sb = new StringBuilder(4096);
            if (_options.PreserveOriginalComments && !string.IsNullOrWhiteSpace(unit.FileHeaderComment))
            {
                sb.AppendLine(unit.FileHeaderComment.Trim());
            }

            sb.AppendLine("// Auto-converted from C++ to C# (.NET Framework 4.8) by CppToCSharpConverter");
            if (!string.IsNullOrEmpty(unit.HeaderFilePath))
                sb.AppendLine("// Source Header: " + System.IO.Path.GetFileName(unit.HeaderFilePath));
            if (!string.IsNullOrEmpty(unit.SourceFilePath))
                sb.AppendLine("// Source Implementation: " + System.IO.Path.GetFileName(unit.SourceFilePath));
            sb.AppendLine();
            sb.AppendLine("using System;");
            sb.AppendLine("using System.Collections.Generic;");
            sb.AppendLine("using System.Data;");
            sb.AppendLine("using System.Diagnostics;");
            sb.AppendLine("using System.IO;");
            sb.AppendLine("using System.Linq;");
            sb.AppendLine("using System.Text;");
            string ns = string.IsNullOrWhiteSpace(targetNamespace) ? "ConvertedCpp" : targetNamespace.Trim();
            if (!string.IsNullOrEmpty(_options.RootNamespace)
                && !string.Equals(ns, _options.RootNamespace, StringComparison.Ordinal))
            {
                sb.AppendLine("using " + _options.RootNamespace + ";");
            }

            if (_symbols.AllNamespaces.Count > 0)
            {
                var extraNs = new List<string>();
                foreach (var otherNs in _symbols.AllNamespaces)
                {
                    if (!string.IsNullOrWhiteSpace(otherNs)
                        && !string.Equals(otherNs, ns, StringComparison.Ordinal)
                        && !string.Equals(otherNs, _options.RootNamespace, StringComparison.Ordinal))
                    {
                        extraNs.Add(otherNs);
                    }
                }
                extraNs.Sort(StringComparer.Ordinal);
                foreach (var otherNs in extraNs)
                {
                    sb.AppendLine("using " + otherNs + ";");
                }
            }

            sb.AppendLine();
            sb.AppendLine("namespace " + ns);
            sb.AppendLine("{");

            bool attachConstantsToSingleClass = ProjectSymbolTable.ShouldAttachConstantsToSingleClass(unit);
            bool needsModuleClass = !attachConstantsToSingleClass
                && (unit.GlobalConstants.Count > 0 || unit.GlobalVariables.Count > 0 || unit.Macros.Count > 0 || unit.FreeFunctions.Count > 0 || unit.HoistedStructs.Count > 0);
            string moduleClassName = CppTextUtils.MakeValidCSharpClassName(unit.StemName) + "Module";

            _currentModuleClassName = needsModuleClass ? moduleClassName : null;
            _currentConstantOwnerName = ProjectSymbolTable.GetConstantOwnerName(unit);
            _currentUnitLocalConstants = new HashSet<string>(StringComparer.Ordinal);
            foreach (var macro in unit.Macros)
            {
                if (!macro.IsFunctionLike && !string.IsNullOrEmpty(macro.Name))
                    _currentUnitLocalConstants.Add(macro.Name);
            }
            foreach (var c in unit.GlobalConstants)
            {
                if (!string.IsNullOrEmpty(c.Name))
                    _currentUnitLocalConstants.Add(c.Name);
            }
            _currentUnitLocalVariables = new HashSet<string>(StringComparer.Ordinal);
            foreach (var gv in unit.GlobalVariables)
            {
                if (!string.IsNullOrEmpty(gv.Name))
                    _currentUnitLocalVariables.Add(gv.Name);
            }
            _currentUnitLocalFreeFunctions = new HashSet<string>(StringComparer.Ordinal);
            foreach (var fn in unit.FreeFunctions)
            {
                if (fn.HasBody && !string.IsNullOrEmpty(fn.Name))
                    _currentUnitLocalFreeFunctions.Add(fn.Name);
            }

            foreach (var en in unit.Enums)
            {
                EmitEnum(sb, en, "    ");
                sb.AppendLine();
            }

            if (needsModuleClass)
            {
                sb.AppendLine("    public static class " + moduleClassName);
                sb.AppendLine("    {");

                foreach (var hoisted in unit.HoistedStructs)
                {
                    EmitClass(sb, hoisted, "        ", null, null, ref totalTodos);
                    sb.AppendLine();
                }

                EmitMacrosAndConstants(sb, unit.Macros, unit.GlobalConstants, "        ", ref totalTodos);

                if (unit.GlobalVariables.Count > 0)
                {
                    var dummyMod = new CppClassModel { Name = moduleClassName, IsStruct = false };
                    foreach (var gv in unit.GlobalVariables)
                    {
                        EmitField(sb, dummyMod, gv, "        ", ref totalTodos);
                    }
                    sb.AppendLine();
                }

                foreach (var fn in unit.FreeFunctions)
                {
                    if (!fn.HasBody)
                    {
                        List<CppMethodModel> candidates;
                        if (_symbols.FreeFunctionModels.TryGetValue(fn.Name, out candidates) && candidates.Exists(c => c.HasBody))
                            continue;
                    }
                    fn.IsStatic = true;
                    EmitMethod(sb, null, fn, "        ", ref totalTodos);
                    sb.AppendLine();
                }

                sb.AppendLine("    }");
                sb.AppendLine();
            }

            for (int i = 0; i < unit.Classes.Count; i++)
            {
                var cls = unit.Classes[i];
                bool includeFileConstants = attachConstantsToSingleClass && i == 0;
                EmitClass(sb, cls, "    ", includeFileConstants ? unit.Macros : null, includeFileConstants ? unit.GlobalConstants : null, ref totalTodos);
                if (i < unit.Classes.Count - 1)
                    sb.AppendLine();
            }

            sb.AppendLine("}");
            return sb.ToString();
        }

        private void EmitMacrosAndConstants(StringBuilder sb, List<CppMacroDefine> macros, List<CppConstantModel> constants, string indent, ref int totalTodos)
        {
            if (macros != null)
            {
                foreach (var m in macros)
                {
                    if (m.IsFunctionLike)
                    {
                        if (!m.IsExpandedInline && _options.EmitTodoCommentsForComplexConstructs)
                        {
                            totalTodos++;
                            sb.AppendLine(indent + "// TODO [CppToCSharp]: Function-like macro #define " + m.Name + "(" + m.Parameters + ") " + m.Body);
                        }
                        continue;
                    }
                    string val = QualifyCrossFileSymbols(CppTextUtils.NormalizeCppStringAndCharLiterals(_translator.TranslateExpression(m.Body, null, null, ref totalTodos)), null, null, null);
                    string inferredType = InferConstantType(val);
                    string name = CppTextUtils.SanitizeIdentifier(m.Name);
                    string modifier = (inferredType == "int" || inferredType == "uint" || inferredType == "long" || inferredType == "ulong"
                        || inferredType == "double" || inferredType == "float" || inferredType == "string" || inferredType == "bool")
                        ? "public const "
                        : "public static readonly ";
                    sb.AppendLine(indent + modifier + inferredType + " " + name + " = " + val + ";");
                }
            }

            if (constants != null)
            {
                foreach (var c in constants)
                {
                    var mapped = _typeMapper.MapType(c.CppType, false, false, null);
                    string val = QualifyCrossFileSymbols(CppTextUtils.NormalizeCppStringAndCharLiterals(_translator.TranslateExpression(c.ValueExpression, null, null, ref totalTodos)), null, null, null);
                    if (mapped.CSharpType == "Guid")
                        val = CppExpressionTranslator.TranslateGuidInitializer(val);
                    string name = CppTextUtils.SanitizeIdentifier(c.Name);
                    bool canBeConst = CppTypeMapper.IsPrimitiveOrValueType(mapped.CSharpType) || mapped.CSharpType == "string";
                    string mod = canBeConst ? "public const " : "public static readonly ";
                    sb.AppendLine(indent + mod + mapped.CSharpType + " " + name + " = " + val + ";");
                }
            }

            if ((macros != null && macros.Count > 0) || (constants != null && constants.Count > 0))
                sb.AppendLine();
        }

        private void EmitEnum(StringBuilder sb, CppEnumModel en, string indent)
        {
            string underlying = string.Empty;
            if (!string.IsNullOrWhiteSpace(en.UnderlyingType))
            {
                string mapped = _typeMapper.MapType(en.UnderlyingType, false, false, null).CSharpType;
                if (mapped != "int") underlying = " : " + mapped;
            }

            sb.AppendLine(indent + en.Access + " enum " + CppTextUtils.SanitizeIdentifier(en.Name) + underlying);
            sb.AppendLine(indent + "{");
            for (int i = 0; i < en.Members.Count; i++)
            {
                var m = en.Members[i];
                string comma = (i < en.Members.Count - 1) ? "," : "";
                if (string.IsNullOrWhiteSpace(m.Value))
                    sb.AppendLine(indent + "    " + CppTextUtils.SanitizeIdentifier(m.Name) + comma);
                else
                    sb.AppendLine(indent + "    " + CppTextUtils.SanitizeIdentifier(m.Name) + " = " + m.Value + comma);
            }

            sb.AppendLine(indent + "}");
        }

        private void EmitClass(StringBuilder sb, CppClassModel cls, string indent, List<CppMacroDefine> attachedMacros, List<CppConstantModel> attachedConstants, ref int totalTodos)
        {
            bool emitCompanionInterface = _symbols.NeedsCompanionInterface(cls.Name);
            string genericSuffix = FormatTemplateParams(cls.TemplateParams);
            if (emitCompanionInterface)
            {
                string ifaceName = "I" + CppTextUtils.SanitizeIdentifier(cls.Name);
                sb.AppendLine(indent + cls.Access + " interface " + ifaceName + genericSuffix);
                sb.AppendLine(indent + "{");
                foreach (var m in cls.Methods)
                {
                    if (m.IsConstructor || m.IsDestructor || !m.IsPureVirtual || m.HasBody) continue;
                    string sig = BuildInterfaceMethodSignature(cls, m);
                    sb.AppendLine(indent + "    " + sig);
                }
                sb.AppendLine(indent + "}");
                sb.AppendLine();
            }

            bool hasDestructor = false;
            foreach (var m in cls.Methods)
            {
                if (m.IsDestructor) { hasDestructor = true; break; }
            }

            bool isAbstract = _symbols.HasUnimplementedAbstractMethods(cls);
            string typeKeyword = (cls.IsStruct && !_options.ConvertStructsToClasses) ? "struct" : "class";
            string abstractKw = (isAbstract && typeKeyword == "class") ? "abstract " : string.Empty;
            var inheritance = new List<string>();
            for (int i = 0; i < cls.BaseClasses.Count; i++)
            {
                string cleanBase = CppTypeMapper.CleanQualifiedName(cls.BaseClasses[i]);
                if (i == 0)
                {
                    inheritance.Add(cleanBase);
                }
                else
                {
                    string baseLookup = cleanBase;
                    int blt = baseLookup.IndexOf('<');
                    if (blt > 0) baseLookup = baseLookup.Substring(0, blt).Trim();
                    if (_symbols.NeedsCompanionInterface(baseLookup))
                    {
                        string ifaceBase = (blt > 0)
                            ? ("I" + baseLookup + cleanBase.Substring(blt))
                            : ("I" + cleanBase);
                        inheritance.Add(ifaceBase);
                    }
                    else if (_options.EmitTodoCommentsForComplexConstructs)
                    {
                        totalTodos++;
                        sb.AppendLine(indent + "// TODO [CppToCSharp]: Additional C++ base class '" + cleanBase + "' requires interface or composition in C#");
                    }
                }
            }

            if (emitCompanionInterface)
            {
                inheritance.Add("I" + CppTextUtils.SanitizeIdentifier(cls.Name) + genericSuffix);
            }

            if (hasDestructor)
            {
                inheritance.Add("IDisposable");
            }

            string inheritClause = inheritance.Count > 0 ? (" : " + string.Join(", ", inheritance)) : string.Empty;
            sb.AppendLine(indent + cls.Access + " " + abstractKw + typeKeyword + " " + CppTextUtils.SanitizeIdentifier(cls.Name) + genericSuffix + inheritClause);
            sb.AppendLine(indent + "{");
            string memberIndent = indent + "    ";

            if ((attachedMacros != null && attachedMacros.Count > 0) || (attachedConstants != null && attachedConstants.Count > 0))
            {
                EmitMacrosAndConstants(sb, attachedMacros, attachedConstants, memberIndent, ref totalTodos);
            }

            foreach (var en in cls.NestedEnums)
            {
                EmitEnum(sb, en, memberIndent);
                sb.AppendLine();
            }

            foreach (var nested in cls.NestedTypes)
            {
                EmitClass(sb, nested, memberIndent, null, null, ref totalTodos);
                sb.AppendLine();
            }

            foreach (var f in cls.Fields)
            {
                EmitField(sb, cls, f, memberIndent, ref totalTodos);
            }

            if (cls.Fields.Count > 0)
                sb.AppendLine();

            if (_options.MapAtlColumnMaps && cls.ColumnMap.Count > 0)
            {
                EmitColumnMap(sb, cls, memberIndent);
                sb.AppendLine();
            }

            if (cls.IsStruct && _options.ConvertStructsToClasses && !isAbstract && !HasZeroArgMethod(cls, "Clone"))
            {
                EmitStructCloneMethod(sb, cls, genericSuffix, memberIndent);
                sb.AppendLine();
            }

            for (int i = 0; i < cls.Methods.Count; i++)
            {
                EmitMethod(sb, cls, cls.Methods[i], memberIndent, ref totalTodos);
                if (i < cls.Methods.Count - 1)
                    sb.AppendLine();
            }

            sb.AppendLine(indent + "}");
        }

        private string BuildInterfaceMethodSignature(CppClassModel cls, CppMethodModel m)
        {
            string genericParams = FormatTemplateParams(m.TemplateParams);
            var csParams = new List<string>();
            foreach (var p in m.Parameters)
            {
                var mapped = _typeMapper.MapType(p.CppType, true, false, cls);
                string mod = string.IsNullOrEmpty(mapped.ParamModifier) ? "" : (mapped.ParamModifier + " ");
                string pName = CppTextUtils.SanitizeIdentifier(p.Name);
                csParams.Add(mod + mapped.CSharpType + " " + pName);
            }
            string retCs = _typeMapper.MapType(m.ReturnCppType, false, true, cls).CSharpType;
            string methodName = CppTextUtils.SanitizeIdentifier(m.Name);
            return retCs + " " + methodName + genericParams + "(" + string.Join(", ", csParams) + ");";
        }

        private static bool HasZeroArgMethod(CppClassModel cls, string methodName)
        {
            foreach (var m in cls.Methods)
            {
                if (string.Equals(m.Name, methodName, StringComparison.Ordinal) && m.Parameters.Count == 0)
                    return true;
            }
            return false;
        }

        private void EmitStructCloneMethod(StringBuilder sb, CppClassModel cls, string genericSuffix, string indent)
        {
            string fullName = CppTextUtils.SanitizeIdentifier(cls.Name) + genericSuffix;
            sb.AppendLine(indent + "public " + fullName + " Clone()");
            sb.AppendLine(indent + "{");
            sb.AppendLine(indent + "    " + fullName + " copy = (" + fullName + ")this.MemberwiseClone();");
            foreach (var f in cls.Fields)
            {
                if (f.IsStatic) continue;
                string fName = CppTextUtils.SanitizeIdentifier(f.Name);
                string cleanBaseCpp = Regex.Replace(f.CppType ?? string.Empty, @"\bconst\b", "").Trim();
                bool isCharArr = f.ArrayDimensions.Count == 1 && (cleanBaseCpp == "char" || cleanBaseCpp == "wchar_t" || cleanBaseCpp == "TCHAR");
                if (f.ArrayDimensions.Count == 1 && !isCharArr)
                {
                    string elemCs = _typeMapper.MapType(f.CppType, false, false, cls).CSharpType;
                    sb.AppendLine(indent + "    if (this." + fName + " != null) copy." + fName + " = (" + elemCs + "[])this." + fName + ".Clone();");
                }
                else if (f.ArrayDimensions.Count == 0 && !f.IsPointer)
                {
                    string fCs = _typeMapper.MapType(f.CppType, false, false, cls).CSharpType;
                    if (_symbols.IsKnownStruct(fCs, cls))
                    {
                        sb.AppendLine(indent + "    if (this." + fName + " != null) copy." + fName + " = this." + fName + ".Clone();");
                    }
                }
            }
            sb.AppendLine(indent + "    return copy;");
            sb.AppendLine(indent + "}");
        }

        private void EmitField(StringBuilder sb, CppClassModel cls, CppFieldModel f, string indent, ref int totalTodos)
        {
            string fieldName = CppTextUtils.SanitizeIdentifier(f.Name);
            string access = cls.IsStruct ? "public" : f.Access;
            if (!cls.IsStruct && cls.HasFriendDeclarations && string.Equals(access, "private", StringComparison.Ordinal))
                access = "internal";
            string staticMod = f.IsStatic ? "static " : string.Empty;

            string cleanBaseCpp = Regex.Replace(f.CppType, @"\bconst\b", "").Trim();
            if (f.ArrayDimensions.Count == 1 && (cleanBaseCpp == "char" || cleanBaseCpp == "wchar_t" || cleanBaseCpp == "TCHAR"))
            {
                string init = string.IsNullOrWhiteSpace(f.Initializer)
                    ? "string.Empty"
                    : QualifyCrossFileSymbols(_translator.TranslateExpression(f.Initializer, cls, null, ref totalTodos), cls, null, null);
                sb.AppendLine(indent + access + " " + staticMod + "string " + fieldName + " = " + init + "; // C++ char[" + f.ArrayDimensions[0] + "]");
                return;
            }

            if (f.ArrayDimensions.Count > 0)
            {
                string elemCs = _typeMapper.MapType(f.CppType, false, false, cls).CSharpType;
                if (f.ArrayDimensions.Count == 1)
                {
                    string dim = QualifyCrossFileSymbols(_translator.TranslateExpression(f.ArrayDimensions[0], cls, null, ref totalTodos), cls, null, null);
                    bool isStruct = _symbols.IsKnownStruct(elemCs, cls);
                    string alloc = isStruct
                        ? "CppRuntime.NewArray<" + elemCs + ">(" + dim + ")"
                        : "new " + elemCs + "[" + dim + "]";
                    sb.AppendLine(indent + access + " " + staticMod + elemCs + "[] " + fieldName + " = " + alloc + ";");
                    return;
                }
                else if (f.ArrayDimensions.Count == 2)
                {
                    string d1 = QualifyCrossFileSymbols(_translator.TranslateExpression(f.ArrayDimensions[0], cls, null, ref totalTodos), cls, null, null);
                    string d2 = QualifyCrossFileSymbols(_translator.TranslateExpression(f.ArrayDimensions[1], cls, null, ref totalTodos), cls, null, null);
                    sb.AppendLine(indent + access + " " + staticMod + elemCs + "[,] " + fieldName + " = new " + elemCs + "[" + d1 + ", " + d2 + "];");
                    return;
                }
            }

            if (f.IsPointer && f.IsAllocatedAsArray)
            {
                string elemRaw = f.CppType.TrimEnd('*').Trim();
                string elemCs = _typeMapper.MapType(elemRaw, false, false, cls).CSharpType;
                sb.AppendLine(indent + access + " " + staticMod + elemCs + "[] " + fieldName + ";");
                return;
            }

            var mapped = _typeMapper.MapType(f.CppType, false, false, cls);
            string initClause = string.Empty;
            if (!string.IsNullOrWhiteSpace(f.Initializer))
            {
                string translatedInit = QualifyCrossFileSymbols(_translator.TranslateExpression(f.Initializer, cls, null, ref totalTodos), cls, null, null);
                if (mapped.CSharpType == "Guid")
                    translatedInit = CppExpressionTranslator.TranslateGuidInitializer(translatedInit);
                initClause = " = " + translatedInit;
            }
            else if (mapped.IsString)
            {
                initClause = " = string.Empty";
            }
            else if (!f.IsPointer && f.ArrayDimensions.Count == 0 && !mapped.IsCppPointer && !mapped.IsVoid
                && ShouldAutoInstantiateMemberField(mapped.CSharpType, cls))
            {
                initClause = mapped.CSharpType == "Guid" ? " = Guid.Empty" : (" = new " + mapped.CSharpType + "()");
            }

            sb.AppendLine(indent + access + " " + staticMod + mapped.CSharpType + " " + fieldName + initClause + ";");
        }

        private bool ShouldAutoInstantiateMemberField(string csType, CppClassModel enclosingClass)
        {
            if (string.IsNullOrWhiteSpace(csType) || CppTypeMapper.IsPrimitiveOrValueType(csType))
                return false;
            if (csType == "Guid")
                return true;
            if (csType == "object" || csType == "IntPtr" || csType == "UIntPtr" || csType == "Delegate" || csType == "CppFileStream")
                return false;
            if (_symbols.EnumNames.Contains(csType))
                return false;
            if (enclosingClass != null && string.Equals(csType, enclosingClass.Name, StringComparison.Ordinal))
                return false;

            if (csType == "CSession" || csType == "CDataSource" || csType == "CFileFind"
                || csType == "CDBErrorInfo" || csType == "CDBPropSet" || csType == "CWinApp"
                || csType == "StringBuilder"
                || csType.StartsWith("CCommand<") || csType.StartsWith("CAccessor<")
                || csType.StartsWith("List<") || csType.StartsWith("Dictionary<")
                || csType.StartsWith("HashSet<") || csType.StartsWith("Queue<")
                || csType.StartsWith("Stack<") || csType.StartsWith("LinkedList<"))
            {
                return true;
            }

            string baseName = csType;
            int lt = baseName.IndexOf('<');
            if (lt > 0) baseName = baseName.Substring(0, lt).Trim();

            CppClassModel fieldCls;
            if (_symbols.Classes.TryGetValue(baseName, out fieldCls))
            {
                if (_symbols.HasUnimplementedAbstractMethods(fieldCls))
                    return false;

                bool hasAnyCtor = false;
                bool hasZeroArgOrAllDefaultCtor = false;
                foreach (var m in fieldCls.Methods)
                {
                    if (!m.IsConstructor) continue;
                    hasAnyCtor = true;
                    bool allHaveDefaults = true;
                    foreach (var p in m.Parameters)
                    {
                        if (string.IsNullOrWhiteSpace(p.DefaultValue))
                        {
                            allHaveDefaults = false;
                            break;
                        }
                    }
                    if (m.Parameters.Count == 0 || allHaveDefaults)
                    {
                        hasZeroArgOrAllDefaultCtor = true;
                        break;
                    }
                }
                return !hasAnyCtor || hasZeroArgOrAllDefaultCtor;
            }

            return false;
        }

        private void EmitColumnMap(StringBuilder sb, CppClassModel cls, string indent)
        {
            sb.AppendLine(indent + "// Converted from ATL BEGIN_COLUMN_MAP / COLUMN_ENTRY");
            sb.AppendLine(indent + "public static readonly DbColumnMapping[] ColumnMappings = new DbColumnMapping[]");
            sb.AppendLine(indent + "{");
            for (int i = 0; i < cls.ColumnMap.Count; i++)
            {
                var entry = cls.ColumnMap[i];
                string comma = (i < cls.ColumnMap.Count - 1) ? "," : "";
                sb.AppendLine(indent + "    new DbColumnMapping(" + entry.Ordinal + ", \"" + entry.FieldName + "\")" + comma);
            }

            sb.AppendLine(indent + "};");
            sb.AppendLine();
            sb.AppendLine(indent + "public virtual void PopulateFromDataReader(IDataReader reader)");
            sb.AppendLine(indent + "{");
            sb.AppendLine(indent + "    if (reader == null) return;");
            foreach (var entry in cls.ColumnMap)
            {
                string fieldName = CppTextUtils.SanitizeIdentifier(entry.FieldName);
                int zeroBased = Math.Max(0, entry.Ordinal - 1);
                string readCall = BuildReaderConversion(cls, entry.FieldName, zeroBased);
                sb.AppendLine(indent + "    if (reader.FieldCount > " + zeroBased + " && !reader.IsDBNull(" + zeroBased + ")) " + fieldName + " = " + readCall + ";");
            }

            sb.AppendLine(indent + "}");
        }

        private string BuildReaderConversion(CppClassModel cls, string fieldName, int zeroBasedIdx)
        {
            foreach (var f in cls.Fields)
            {
                if (string.Equals(f.Name, fieldName, StringComparison.Ordinal))
                {
                    string baseCpp = Regex.Replace(f.CppType, @"\bconst\b", "").Trim();
                    if (f.ArrayDimensions.Count > 0 && (baseCpp == "char" || baseCpp == "wchar_t"))
                        return "Convert.ToString(reader.GetValue(" + zeroBasedIdx + "))";
                    string cs = _typeMapper.MapType(f.CppType, false, false, cls).CSharpType;
                    switch (cs)
                    {
                        case "int": return "Convert.ToInt32(reader.GetValue(" + zeroBasedIdx + "))";
                        case "long": return "Convert.ToInt64(reader.GetValue(" + zeroBasedIdx + "))";
                        case "short": return "Convert.ToInt16(reader.GetValue(" + zeroBasedIdx + "))";
                        case "float": return "Convert.ToSingle(reader.GetValue(" + zeroBasedIdx + "))";
                        case "double": return "Convert.ToDouble(reader.GetValue(" + zeroBasedIdx + "))";
                        case "bool": return "Convert.ToBoolean(reader.GetValue(" + zeroBasedIdx + "))";
                        default: return "Convert.ToString(reader.GetValue(" + zeroBasedIdx + "))";
                    }
                }
            }

            return "Convert.ToString(reader.GetValue(" + zeroBasedIdx + "))";
        }

        private void EmitMethod(StringBuilder sb, CppClassModel cls, CppMethodModel m, string indent, ref int totalTodos)
        {
            if (m.IsDeleted)
            {
                sb.AppendLine(indent + "// Deleted in C++: " + m.Name);
                return;
            }

            // C++ entry point int main(...) -> valid C# Main(string[] args) with argv[0] preserved
            if (cls == null && string.Equals(m.Name, "main", StringComparison.Ordinal))
            {
                var retMain = _typeMapper.MapType(m.ReturnCppType, false, true, null);
                string mainRet = (retMain.CSharpType == "void") ? "void" : "int";
                sb.AppendLine(indent + "public static " + mainRet + " Main(string[] args)");
                sb.AppendLine(indent + "{");
                if (m.Parameters.Count >= 2 && !string.IsNullOrEmpty(m.Parameters[1].Name))
                {
                    string argcName = !string.IsNullOrEmpty(m.Parameters[0].Name) ? CppTextUtils.SanitizeIdentifier(m.Parameters[0].Name) : "argc";
                    string argvName = CppTextUtils.SanitizeIdentifier(m.Parameters[1].Name);
                    sb.AppendLine(indent + "    string[] " + argvName + " = new string[1 + (args != null ? args.Length : 0)];");
                    sb.AppendLine(indent + "    " + argvName + "[0] = (System.Reflection.Assembly.GetEntryAssembly() ?? System.Reflection.Assembly.GetExecutingAssembly()).Location ?? string.Empty;");
                    sb.AppendLine(indent + "    if (args != null && args.Length > 0) Array.Copy(args, 0, " + argvName + ", 1, args.Length);");
                    sb.AppendLine(indent + "    int " + argcName + " = " + argvName + ".Length;");
                }
                else if (m.Parameters.Count >= 1 && !string.IsNullOrEmpty(m.Parameters[0].Name))
                {
                    string argcName = CppTextUtils.SanitizeIdentifier(m.Parameters[0].Name);
                    sb.AppendLine(indent + "    int " + argcName + " = 1 + (args != null ? args.Length : 0);");
                }
                if (m.HasBody)
                {
                    EmitTranslatedBodyLines(sb, m, null, indent + "    ", ref totalTodos);
                    if (mainRet == "int" && !MainBodyAlwaysReturns(m.RawBody))
                        sb.AppendLine(indent + "    return 0;");
                }
                else if (mainRet == "int")
                {
                    sb.AppendLine(indent + "    return 0;");
                }
                sb.AppendLine(indent + "}");
                return;
            }

            string genericParams = FormatTemplateParams(m.TemplateParams);
            var csParams = new List<string>();
            foreach (var p in m.Parameters)
            {
                var mapped = _typeMapper.MapType(p.CppType, true, false, cls);
                string mod = string.IsNullOrEmpty(mapped.ParamModifier) ? "" : (mapped.ParamModifier + " ");
                string pName = CppTextUtils.SanitizeIdentifier(p.Name);
                string defVal = string.Empty;
                if (string.IsNullOrEmpty(mod) && !string.IsNullOrWhiteSpace(p.DefaultValue))
                {
                    int dummy = 0;
                    string translatedDef = QualifyCrossFileSymbols(_translator.TranslateExpression(p.DefaultValue, cls, null, ref dummy), cls, null, null);
                    if (translatedDef == "string.Empty") translatedDef = "\"\"";
                    if (translatedDef == "0" && (mapped.IsString || (!mapped.IsCppPointer && !CppTypeMapper.IsPrimitiveOrValueType(mapped.CSharpType) && !_symbols.EnumNames.Contains(mapped.CSharpType))))
                        translatedDef = "null";
                    if (IsValidDefaultParamValue(translatedDef, mapped.CSharpType))
                        defVal = " = " + translatedDef;
                }

                csParams.Add(mod + mapped.CSharpType + " " + pName + defVal);
            }

            string paramList = string.Join(", ", csParams);

            string effectiveAccess = m.Access;
            if (cls != null && cls.HasFriendDeclarations && string.Equals(effectiveAccess, "private", StringComparison.Ordinal))
                effectiveAccess = "internal";

            if (m.IsConstructor)
            {
                string baseCall = string.Empty;
                var memberInits = new List<string>();
                ParseConstructorInitializerList(m.InitializerList, cls, out baseCall, memberInits, ref totalTodos);
                sb.AppendLine(indent + effectiveAccess + " " + CppTextUtils.SanitizeIdentifier(m.Name) + "(" + paramList + ")" + baseCall);
                sb.AppendLine(indent + "{");
                foreach (var initStmt in memberInits)
                {
                    sb.AppendLine(indent + "    " + QualifyCrossFileSymbols(initStmt, cls, m, null));
                }

                if (m.HasBody)
                {
                    EmitTranslatedBodyLines(sb, m, cls, indent + "    ", ref totalTodos);
                }
                else if (!m.IsDefaulted && memberInits.Count == 0 && string.IsNullOrEmpty(baseCall))
                {
                    // Empty constructor body is valid
                }
                sb.AppendLine(indent + "}");
                return;
            }

            if (m.IsDestructor)
            {
                bool isValueStruct = (cls != null && cls.IsStruct && !_options.ConvertStructsToClasses);
                bool hasBaseDtor = (cls != null && !isValueStruct && _symbols.HasDestructorInBaseChain(cls));
                string dtorHeader;
                if (cls == null)
                    dtorHeader = "public static void DisposeModule()";
                else if (isValueStruct)
                    dtorHeader = "public void Dispose()";
                else if (hasBaseDtor)
                    dtorHeader = "public override void Dispose()";
                else
                    dtorHeader = "public virtual void Dispose()";

                sb.AppendLine(indent + dtorHeader);
                sb.AppendLine(indent + "{");
                EmitTranslatedBodyLines(sb, m, cls, indent + "    ", ref totalTodos);
                if (hasBaseDtor && (string.IsNullOrEmpty(m.RawBody) || !m.RawBody.Contains("base.Dispose")))
                {
                    sb.AppendLine(indent + "    base.Dispose();");
                }
                sb.AppendLine(indent + "}");
                return;
            }

            var retMapped = _typeMapper.MapType(m.ReturnCppType, false, true, cls);
            string retCs = retMapped.CSharpType;

            if (m.IsOperator && cls != null)
            {
                string csharpOp = TryTranslateCSharpOperator(m.Name);
                if (csharpOp != null)
                {
                    string ownerType = CppTextUtils.SanitizeIdentifier(cls.Name) + FormatTemplateParams(cls.TemplateParams);
                    string opParams = (m.Parameters.Count == 1 && !m.IsStatic)
                        ? (ownerType + " lhs, " + paramList)
                        : paramList;
                    sb.AppendLine(indent + "public static " + retCs + " " + csharpOp + "(" + opParams + ")");
                    sb.AppendLine(indent + "{");
                    if (m.HasBody)
                        EmitTranslatedBodyLines(sb, m, cls, indent + "    ", ref totalTodos);
                    else
                    {
                        totalTodos++;
                        sb.AppendLine(indent + "    throw new NotImplementedException();");
                    }
                    sb.AppendLine(indent + "}");
                    return;
                }
            }

            bool isVirtualFamily = !m.IsStatic && (m.IsPureVirtual || m.IsOverride || m.IsVirtual);
            string accessMod = (isVirtualFamily && string.Equals(effectiveAccess, "private", StringComparison.Ordinal))
                ? "protected"
                : effectiveAccess;
            string mods = accessMod + " ";

            bool hasBaseVirtualMatch = (cls != null
                && (m.IsOverride || (m.IsVirtual && _options.MapVirtualToOverrideForDerivedClasses))
                && _symbols.HasVirtualMethodInBaseChain(cls, m.Name, m.Parameters));
            bool hasKnownPrimaryBase = (cls != null && cls.BaseClasses.Count > 0 && _symbols.Classes.ContainsKey(CppTypeMapper.CleanQualifiedName(cls.BaseClasses[0])));
            bool shouldOverride = hasBaseVirtualMatch || (m.IsOverride && cls != null && cls.BaseClasses.Count > 0 && !hasKnownPrimaryBase);

            if (m.IsStatic)
            {
                mods += "static ";
            }
            else if (m.IsPureVirtual && !m.HasBody)
            {
                mods += "abstract ";
            }
            else if (shouldOverride && (hasBaseVirtualMatch || m.IsOverride))
            {
                mods += "override ";
            }
            else if (m.IsVirtual || m.IsPureVirtual || m.IsOverride)
            {
                mods += "virtual ";
            }

            string methodName = m.IsOperator ? TranslateOperatorName(m.Name, ref totalTodos) : CppTextUtils.SanitizeIdentifier(m.Name);
            if (m.IsPureVirtual && !m.HasBody)
            {
                sb.AppendLine(indent + mods + retCs + " " + methodName + genericParams + "(" + paramList + ");");
                return;
            }

            sb.AppendLine(indent + mods + retCs + " " + methodName + genericParams + "(" + paramList + ")");
            sb.AppendLine(indent + "{");
            if (m.HasBody)
            {
                EmitTranslatedBodyLines(sb, m, cls, indent + "    ", ref totalTodos);
            }
            else if (m.IsDefaulted)
            {
                // Defaulted method
            }
            else
            {
                totalTodos++;
                sb.AppendLine(indent + "    // TODO [CppToCSharp]: Implementation not found in provided C++ files.");
                sb.AppendLine(indent + "    throw new NotImplementedException();");
            }

            sb.AppendLine(indent + "}");
        }

        private void EmitTranslatedBodyLines(StringBuilder sb, CppMethodModel m, CppClassModel cls, string baseIndent, ref int totalTodos)
        {
            if (string.IsNullOrWhiteSpace(m.RawBody)) return;
            int bodyTodos;
            List<HashSet<string>> perLineLocals;
            List<string> lines = _translator.TranslateMethodBody(m.RawBody, cls, m, out bodyTodos, out perLineLocals);
            totalTodos += bodyTodos;

            int indentLevel = 0;
            for (int idx = 0; idx < lines.Count; idx++)
            {
                string line = lines[idx].Trim();
                if (string.IsNullOrEmpty(line))
                {
                    sb.AppendLine();
                    continue;
                }

                HashSet<string> localNames = (perLineLocals != null && idx < perLineLocals.Count) ? perLineLocals[idx] : null;
                line = QualifyCrossFileSymbols(line, cls, m, localNames);

                if (line.StartsWith("}"))
                {
                    if (indentLevel > 0) indentLevel--;
                }

                string extraIndent = new string(' ', indentLevel * 4);
                if ((line.StartsWith("case ") || line.StartsWith("default:")) && indentLevel > 0)
                {
                    extraIndent = new string(' ', (indentLevel - 1) * 4);
                }

                sb.AppendLine(baseIndent + extraIndent + line);

                string codeWithoutTrailingComment;
                CppTextUtils.ExtractTrailingLineComment(line, out codeWithoutTrailingComment);
                if (codeWithoutTrailingComment.Trim().EndsWith("{") && !line.StartsWith("//"))
                {
                    indentLevel++;
                }
            }
        }

        /// <summary>
        /// Qualifies cross-file C++ global constants, free functions, global variables, and unscoped enum members
        /// so they compile in C# without 'using static' (C# 5 / 7.3 compatible).
        /// </summary>
        private string QualifyCrossFileSymbols(string code, CppClassModel currentClass, CppMethodModel currentMethod, HashSet<string> localVarNames)
        {
            if (string.IsNullOrWhiteSpace(code)) return code;

            var shadowedNames = new HashSet<string>(StringComparer.Ordinal);
            if (currentMethod != null)
            {
                foreach (var p in currentMethod.Parameters)
                    if (!string.IsNullOrEmpty(p.Name)) shadowedNames.Add(p.Name);
            }
            if (localVarNames != null)
            {
                foreach (var ln in localVarNames)
                    if (!string.IsNullOrEmpty(ln)) shadowedNames.Add(ln);
            }

            // 1. Free function calls: ident( -> OwnerModule.ident(
            string result = CppTextUtils.ReplaceOutsideStringsAndComments(code, @"(?<!\.)\b([A-Za-z_]\w*)\s*\(", match =>
            {
                string fnName = match.Groups[1].Value;
                if (shadowedNames.Contains(fnName)) return match.Value;
                if (currentClass != null && _symbols.HasMemberInHierarchy(currentClass, fnName)) return match.Value;

                if (_currentUnitLocalFreeFunctions != null && _currentUnitLocalFreeFunctions.Contains(fnName) && !string.IsNullOrEmpty(_currentModuleClassName))
                {
                    if (currentClass == null) return match.Value;
                    return _currentModuleClassName + "." + fnName + "(";
                }

                string owner;
                if (_symbols.FreeFunctionOwners.TryGetValue(fnName, out owner))
                {
                    bool alreadyInOwner = (currentClass == null && string.Equals(owner, _currentModuleClassName, StringComparison.Ordinal));
                    if (!alreadyInOwner)
                        return owner + "." + fnName + "(";
                }
                return match.Value;
            });

            // 2. Unscoped enum members, global constants/macros, and global variables (not preceded by '.' and not followed by '(')
            result = CppTextUtils.ReplaceOutsideStringsAndComments(result, @"(?<!\.)\b([A-Za-z_]\w*)\b(?!\s*\()", match =>
            {
                string ident = match.Groups[1].Value;
                if (shadowedNames.Contains(ident)) return match.Value;
                if (currentClass != null && _symbols.HasMemberInHierarchy(currentClass, ident)) return match.Value;

                string enumQual;
                if (_symbols.UnscopedEnumMembers.TryGetValue(ident, out enumQual))
                    return enumQual;

                if (_currentUnitLocalConstants != null && _currentUnitLocalConstants.Contains(ident) && !string.IsNullOrEmpty(_currentConstantOwnerName))
                {
                    bool alreadyInLocalOwner = (currentClass == null && string.Equals(_currentConstantOwnerName, _currentModuleClassName, StringComparison.Ordinal))
                        || (currentClass != null && string.Equals(_currentConstantOwnerName, currentClass.Name, StringComparison.Ordinal));
                    return alreadyInLocalOwner ? match.Value : (_currentConstantOwnerName + "." + ident);
                }

                if (_currentUnitLocalVariables != null && _currentUnitLocalVariables.Contains(ident) && !string.IsNullOrEmpty(_currentModuleClassName))
                {
                    return (currentClass == null) ? match.Value : (_currentModuleClassName + "." + ident);
                }

                string constOwner;
                if (_symbols.GlobalConstantOwners.TryGetValue(ident, out constOwner))
                {
                    bool alreadyInOwner = (currentClass == null && string.Equals(constOwner, _currentModuleClassName, StringComparison.Ordinal))
                        || (currentClass != null && string.Equals(constOwner, currentClass.Name, StringComparison.Ordinal));
                    if (!alreadyInOwner)
                        return constOwner + "." + ident;
                }

                string varOwner;
                if (_symbols.GlobalVariableOwners.TryGetValue(ident, out varOwner))
                {
                    bool alreadyInOwner = (currentClass == null && string.Equals(varOwner, _currentModuleClassName, StringComparison.Ordinal));
                    if (!alreadyInOwner)
                        return varOwner + "." + ident;
                }

                // Bare free function reference used as callback/delegate (e.g. SetConsoleCtrlHandler(ExitHandler, true))
                if (_currentUnitLocalFreeFunctions != null && _currentUnitLocalFreeFunctions.Contains(ident) && !string.IsNullOrEmpty(_currentModuleClassName))
                {
                    return (currentClass == null) ? match.Value : (_currentModuleClassName + "." + ident);
                }

                string fnOwner;
                if (_symbols.FreeFunctionOwners.TryGetValue(ident, out fnOwner))
                {
                    bool alreadyInOwner = (currentClass == null && string.Equals(fnOwner, _currentModuleClassName, StringComparison.Ordinal));
                    if (!alreadyInOwner)
                        return fnOwner + "." + ident;
                }

                return match.Value;
            });

            return result;
        }

        private void ParseConstructorInitializerList(string initList, CppClassModel cls, out string baseCall, List<string> memberInits, ref int totalTodos)
        {
            baseCall = string.Empty;
            if (string.IsNullOrWhiteSpace(initList)) return;
            var items = CppTextUtils.SplitTopLevel(initList, ',', true);
            foreach (var rawItem in items)
            {
                string item = rawItem.Trim();
                int openP = item.IndexOf('(');
                int closeP = item.LastIndexOf(')');
                if (openP <= 0 || closeP <= openP)
                {
                    // Handle C++11 brace initializer in member init list: member{expr}
                    int openB = item.IndexOf('{');
                    int closeB = item.LastIndexOf('}');
                    if (openB > 0 && closeB > openB)
                    {
                        string bTarget = item.Substring(0, openB).Trim();
                        string bArgs = item.Substring(openB + 1, closeB - openB - 1).Trim();
                        string bCs = string.IsNullOrEmpty(bArgs) ? string.Empty : _translator.TranslateExpression(bArgs, cls, null, ref totalTodos);
                        memberInits.Add("this." + CppTextUtils.SanitizeIdentifier(bTarget) + " = " + bCs + ";");
                    }
                    continue;
                }

                string target = item.Substring(0, openP).Trim();
                string argsRaw = item.Substring(openP + 1, closeP - openP - 1).Trim();
                string argsCs = string.IsNullOrEmpty(argsRaw) ? string.Empty : _translator.TranslateExpression(argsRaw, cls, null, ref totalTodos);

                // Delegating constructor: MyClass(x) : MyClass(x, 0) -> : this(x, 0)
                if (cls != null && string.Equals(CppTypeMapper.CleanQualifiedName(target), cls.Name, StringComparison.Ordinal))
                {
                    baseCall = " : this(" + argsCs + ")";
                    continue;
                }

                bool isBase = false;
                if (cls != null)
                {
                    foreach (var b in cls.BaseClasses)
                    {
                        string baseSimple = CppTypeMapper.CleanQualifiedName(b);
                        int lt = baseSimple.IndexOf('<');
                        if (lt > 0) baseSimple = baseSimple.Substring(0, lt).Trim();
                        string targetSimple = CppTypeMapper.CleanQualifiedName(target);
                        int tlt = targetSimple.IndexOf('<');
                        if (tlt > 0) targetSimple = targetSimple.Substring(0, tlt).Trim();

                        if (string.Equals(baseSimple, targetSimple, StringComparison.Ordinal))
                        {
                            isBase = true;
                            break;
                        }
                    }
                }

                if (isBase)
                {
                    baseCall = " : base(" + argsCs + ")";
                }
                else
                {
                    CppFieldModel matchedField = null;
                    if (cls != null)
                    {
                        foreach (var f in cls.Fields)
                        {
                            if (string.Equals(f.Name, target, StringComparison.Ordinal))
                            {
                                matchedField = f;
                                break;
                            }
                        }
                    }

                    if (matchedField != null)
                    {
                        var mappedField = _typeMapper.MapType(matchedField.CppType, false, false, cls);
                        if (argsCs == "0" && (matchedField.IsPointer || !CppTypeMapper.IsPrimitiveOrValueType(mappedField.CSharpType)))
                        {
                            argsCs = "null";
                        }
                        else if (mappedField.IsString && string.IsNullOrEmpty(argsCs))
                        {
                            argsCs = "string.Empty";
                        }
                        else if (!mappedField.IsString && !mappedField.IsCppPointer && !CppTypeMapper.IsPrimitiveOrValueType(mappedField.CSharpType)
                            && (argsRaw.Contains(",") || string.IsNullOrEmpty(argsRaw) || _symbols.Classes.ContainsKey(mappedField.CSharpType) || mappedField.CSharpType.Contains("<")))
                        {
                            argsCs = "new " + mappedField.CSharpType + "(" + argsCs + ")";
                        }
                    }

                    memberInits.Add("this." + CppTextUtils.SanitizeIdentifier(target) + " = " + argsCs + ";");
                }
            }
        }

        private static string TryTranslateCSharpOperator(string rawOp)
        {
            string op = Regex.Replace(rawOp, @"\s+", "");
            switch (op)
            {
                case "operator+": return "operator +";
                case "operator-": return "operator -";
                case "operator*": return "operator *";
                case "operator/": return "operator /";
                case "operator%": return "operator %";
                case "operator==": return "operator ==";
                case "operator!=": return "operator !=";
                case "operator<": return "operator <";
                case "operator>": return "operator >";
                case "operator<=": return "operator <=";
                case "operator>=": return "operator >=";
                default: return null;
            }
        }

        private string TranslateOperatorName(string rawOp, ref int totalTodos)
        {
            string op = Regex.Replace(rawOp, @"\s+", "");
            if (op == "operator=") return "Assign";
            if (op == "operator[]") return "GetAt";
            if (op == "operator()") return "Invoke";
            totalTodos++;
            return CppTextUtils.MakeValidCSharpClassName(op);
        }

        private static bool MainBodyAlwaysReturns(string rawBody)
        {
            if (string.IsNullOrWhiteSpace(rawBody)) return false;
            string stripped = CppTextUtils.StripComments(rawBody, true);
            var stmts = new List<string>();
            foreach (var raw in stripped.Split('\n'))
            {
                string t = raw.Trim();
                if (!string.IsNullOrEmpty(t) && !t.StartsWith("#"))
                    stmts.Add(t);
            }
            return RangeAlwaysReturns(stmts, 0, stmts.Count - 1);
        }

        private static bool RangeAlwaysReturns(List<string> lines, int start, int end)
        {
            while (end >= start && string.IsNullOrWhiteSpace(lines[end])) end--;
            if (end < start) return false;

            string last = lines[end];
            // Single-line return/throw statement at end of range (not an 'else return ...;' alone)
            if (Regex.IsMatch(last, @"^(?:return\b|throw\b)"))
                return true;

            // Else block/statement at the end: need BOTH 'else' AND matching 'if' to return
            int elseIdx = -1;
            bool combinedCloseElse = false;
            bool elseReturns = false;

            if (Regex.IsMatch(last, @"^(?:\}\s*)?else\b"))
            {
                elseReturns = Regex.IsMatch(last, @"\b(?:return|throw)\b");
                elseIdx = end;
                combinedCloseElse = last.StartsWith("}", StringComparison.Ordinal);
            }
            else if (last == "}")
            {
                int braceMatch = FindMatchingOpenBraceLine(lines, start, end);
                if (braceMatch < start) return false;
                string openLine = lines[braceMatch];
                int headerIdx = braceMatch;
                if (openLine == "{" && braceMatch > start) headerIdx = braceMatch - 1;
                string header = lines[headerIdx];
                if (Regex.IsMatch(header, @"^(?:\}\s*)?else\b"))
                {
                    elseReturns = RangeAlwaysReturns(lines, braceMatch + 1, end - 1);
                    elseIdx = headerIdx;
                    combinedCloseElse = header.StartsWith("}", StringComparison.Ordinal);
                }
                else
                {
                    return false;
                }
            }
            else
            {
                return false;
            }

            if (!elseReturns || (elseIdx <= start && !combinedCloseElse)) return false;

            // Check matching preceding 'if (...)' block
            if (combinedCloseElse)
            {
                int ifOpenIdx = FindMatchingOpenBraceLine(lines, start, elseIdx, true);
                if (ifOpenIdx < start) return false;
                return RangeAlwaysReturns(lines, ifOpenIdx + 1, elseIdx - 1);
            }

            int ifCloseIdx = elseIdx - 1;
            if (lines[ifCloseIdx] == "}")
            {
                int ifOpenIdx = FindMatchingOpenBraceLine(lines, start, ifCloseIdx);
                if (ifOpenIdx < start) return false;
                return RangeAlwaysReturns(lines, ifOpenIdx + 1, ifCloseIdx - 1);
            }
            return Regex.IsMatch(lines[ifCloseIdx], @"\b(?:return|throw)\b");
        }

        private static int FindMatchingOpenBraceLine(List<string> lines, int minIdx, int closeIdx, bool startFromLeadingClose = false)
        {
            int depth = 0;
            for (int i = closeIdx; i >= minIdx; i--)
            {
                string t = lines[i];
                int startK = (i == closeIdx && startFromLeadingClose)
                    ? t.IndexOf('}')
                    : t.Length - 1;
                for (int k = startK; k >= 0; k--)
                {
                    if (t[k] == '}') depth++;
                    else if (t[k] == '{')
                    {
                        depth--;
                        if (depth == 0) return i;
                    }
                }
            }
            return -1;
        }

        private static bool IsValidDefaultParamValue(string expr, string csType)
        {
            if (string.IsNullOrWhiteSpace(expr)) return false;
            string t = expr.Trim();
            if (t == "null" || t == "true" || t == "false") return true;
            if (t.StartsWith("\"") && t.EndsWith("\"")) return true;
            if (t.StartsWith("'") && t.EndsWith("'")) return true;
            if (t.StartsWith("default(") && t.EndsWith(")")) return true;
            if (Regex.IsMatch(t, @"^[+-]?(?:0x[0-9A-Fa-f]+|\d+(?:\.\d+)?(?:[eE][+-]?\d+)?)[fFdDlLuU]*$")) return true;
            // Enum member or qualified const (e.g., MyEnum.Val)
            if (Regex.IsMatch(t, @"^[A-Za-z_]\w*(?:\.[A-Za-z_]\w*)*$") && csType != "object") return true;
            return false;
        }

        private static string FormatTemplateParams(string templateParams)
        {
            if (string.IsNullOrWhiteSpace(templateParams)) return string.Empty;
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

        private static string InferConstantType(string expr)
        {
            string t = expr.Trim();
            if (t.StartsWith("\"") && t.EndsWith("\"")) return "string";
            if (t.StartsWith("'") && t.EndsWith("'")) return "char";
            if (t == "true" || t == "false") return "bool";

            if (t.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
            {
                string upper = t.ToUpperInvariant();
                if (upper.EndsWith("UL") || upper.EndsWith("LU")) return "ulong";
                if (upper.EndsWith("L")) return "long";
                if (upper.EndsWith("U")) return "uint";
                return "int";
            }

            if (t.EndsWith("UL", StringComparison.OrdinalIgnoreCase) || t.EndsWith("LU", StringComparison.OrdinalIgnoreCase))
                return "ulong";
            if (t.EndsWith("L", StringComparison.OrdinalIgnoreCase))
                return "long";
            if (t.EndsWith("U", StringComparison.OrdinalIgnoreCase))
                return "uint";
            if (t.EndsWith("f", StringComparison.OrdinalIgnoreCase) && Regex.IsMatch(t, @"^[+-]?\d+(?:\.\d+)?[fF]$"))
                return "float";
            if (t.Contains(".") || Regex.IsMatch(t, @"\b\d+[eE][+-]?\d+\b") || t.Contains("Math."))
                return "double";

            int dummy;
            if (int.TryParse(t, out dummy)) return "int";
            long dummyLong;
            if (long.TryParse(t, out dummyLong)) return "long";
            return "int";
        }
    }
}
