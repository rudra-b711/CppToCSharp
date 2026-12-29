using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using CppToCSharpConverter.Core;

namespace CppToCSharpConverter.Models
{
    public class ConversionOptions
    {
        public string RootNamespace { get; set; }
        public string ProjectName { get; set; }
        public bool PairHeaderAndSourceFiles { get; set; }
        public bool ScanVcxprojOnly { get; set; }
        public bool GenerateRuntimeHelpers { get; set; }
        public bool GenerateExternalBaseStubs { get; set; }
        public bool GenerateCsproj { get; set; }
        public bool GenerateSolution { get; set; }
        public bool RunCompileCheck { get; set; }
        public bool ConvertStructsToClasses { get; set; }
        public bool MapAtlColumnMaps { get; set; }
        public bool MapVirtualToOverrideForDerivedClasses { get; set; }
        public bool PreserveOriginalComments { get; set; }
        public bool EmitTodoCommentsForComplexConstructs { get; set; }
        public bool IncludeLegacyEdsDbStubs { get; set; }
        public List<string> PreprocessorDefinitions { get; set; }

        public ConversionOptions()
        {
            RootNamespace = "ConvertedCpp";
            ProjectName = "ConvertedCppProject";
            PairHeaderAndSourceFiles = true;
            ScanVcxprojOnly = false;
            GenerateRuntimeHelpers = true;
            GenerateExternalBaseStubs = false;
            GenerateCsproj = true;
            GenerateSolution = true;
            RunCompileCheck = true;
            ConvertStructsToClasses = true;
            MapAtlColumnMaps = true;
            MapVirtualToOverrideForDerivedClasses = true;
            PreserveOriginalComments = true;
            EmitTodoCommentsForComplexConstructs = true;
            IncludeLegacyEdsDbStubs = false;
            PreprocessorDefinitions = new List<string>();
        }
    }

    public class CppSourceUnit
    {
        public string StemName { get; set; }
        public string HeaderFilePath { get; set; }
        public string SourceFilePath { get; set; }
        public string RelativeFolder { get; set; }
        public string TargetNamespace { get; set; }
        public string FileHeaderComment { get; set; }
        public List<string> Includes { get; set; }
        public List<string> Namespaces { get; set; }
        public List<string> PreprocessorSymbols { get; set; }
        public List<CppMacroDefine> Macros { get; set; }
        public List<CppConstantModel> GlobalConstants { get; set; }
        public List<CppFieldModel> GlobalVariables { get; set; }
        public List<CppTypedefModel> Typedefs { get; set; }
        public List<CppEnumModel> Enums { get; set; }
        public List<CppClassModel> Classes { get; set; }
        public List<CppClassModel> HoistedStructs { get; set; }
        public List<CppMethodModel> FreeFunctions { get; set; }
        public List<string> Warnings { get; set; }

        public CppSourceUnit()
        {
            StemName = string.Empty;
            RelativeFolder = string.Empty;
            TargetNamespace = string.Empty;
            FileHeaderComment = string.Empty;
            Includes = new List<string>();
            Namespaces = new List<string>();
            PreprocessorSymbols = new List<string>();
            Macros = new List<CppMacroDefine>();
            GlobalConstants = new List<CppConstantModel>();
            GlobalVariables = new List<CppFieldModel>();
            Typedefs = new List<CppTypedefModel>();
            Enums = new List<CppEnumModel>();
            Classes = new List<CppClassModel>();
            HoistedStructs = new List<CppClassModel>();
            FreeFunctions = new List<CppMethodModel>();
            Warnings = new List<string>();
        }
    }

    public class CppMacroDefine
    {
        public string Name { get; set; }
        public string Parameters { get; set; }
        public string Body { get; set; }
        public bool IsFunctionLike { get; set; }
        public bool IsExpandedInline { get; set; }
        public string Comment { get; set; }
    }

    public class CppConstantModel
    {
        public string CppType { get; set; }
        public string Name { get; set; }
        public string ValueExpression { get; set; }
        public bool IsStatic { get; set; }
        public string Comment { get; set; }
    }

    public class CppTypedefModel
    {
        public string Alias { get; set; }
        public string UnderlyingCppType { get; set; }
    }

    public class CppEnumModel
    {
        public string Name { get; set; }
        public string UnderlyingType { get; set; }
        public bool IsEnumClass { get; set; }
        public string Access { get; set; }
        public List<CppEnumMember> Members { get; set; }

        public CppEnumModel()
        {
            Access = "public";
            Members = new List<CppEnumMember>();
        }
    }

    public class CppEnumMember
    {
        public string Name { get; set; }
        public string Value { get; set; }
        public string Comment { get; set; }
    }

    public class CppClassModel
    {
        public string Name { get; set; }
        public bool IsStruct { get; set; }
        public bool HasFriendDeclarations { get; set; }
        public string Access { get; set; }
        public string TemplateParams { get; set; }
        public List<string> BaseClasses { get; set; }
        public List<CppClassModel> NestedTypes { get; set; }
        public List<CppEnumModel> NestedEnums { get; set; }
        public List<CppFieldModel> Fields { get; set; }
        public List<CppMethodModel> Methods { get; set; }
        public List<CppColumnMapEntry> ColumnMap { get; set; }
        public string LeadingComment { get; set; }

        public CppClassModel()
        {
            Access = "public";
            TemplateParams = string.Empty;
            BaseClasses = new List<string>();
            NestedTypes = new List<CppClassModel>();
            NestedEnums = new List<CppEnumModel>();
            Fields = new List<CppFieldModel>();
            Methods = new List<CppMethodModel>();
            ColumnMap = new List<CppColumnMapEntry>();
            LeadingComment = string.Empty;
        }
    }

    public class CppFieldModel
    {
        public string Name { get; set; }
        public string CppType { get; set; }
        public string Access { get; set; }
        public bool IsStatic { get; set; }
        public bool IsConst { get; set; }
        public bool IsPointer { get; set; }
        public bool IsAllocatedAsArray { get; set; }
        public List<string> ArrayDimensions { get; set; }
        public string Initializer { get; set; }
        public string Comment { get; set; }

        public CppFieldModel()
        {
            Access = "private";
            ArrayDimensions = new List<string>();
            Initializer = string.Empty;
            Comment = string.Empty;
        }
    }

    public class CppMethodModel
    {
        public string ClassName { get; set; }
        public string QualifierPath { get; set; }
        public string Name { get; set; }
        public string ReturnCppType { get; set; }
        public string Access { get; set; }
        public string TemplateParams { get; set; }
        public bool IsConstructor { get; set; }
        public bool IsDestructor { get; set; }
        public bool IsVirtual { get; set; }
        public bool IsPureVirtual { get; set; }
        public bool IsOverride { get; set; }
        public bool IsStatic { get; set; }
        public bool IsConstMethod { get; set; }
        public bool IsOperator { get; set; }
        public bool IsDeleted { get; set; }
        public bool IsDefaulted { get; set; }
        public string InitializerList { get; set; }
        public List<CppParameterModel> Parameters { get; set; }
        public string RawBody { get; set; }
        public bool HasBody { get; set; }
        public string Comment { get; set; }

        public CppMethodModel()
        {
            ClassName = string.Empty;
            QualifierPath = string.Empty;
            ReturnCppType = "void";
            Access = "public";
            TemplateParams = string.Empty;
            InitializerList = string.Empty;
            Parameters = new List<CppParameterModel>();
            RawBody = string.Empty;
            Comment = string.Empty;
        }
    }

    public class CppParameterModel
    {
        public string CppType { get; set; }
        public string Name { get; set; }
        public string DefaultValue { get; set; }
        public bool IsConst { get; set; }
        public bool IsPointer { get; set; }
        public bool IsReference { get; set; }
    }

    public class CppColumnMapEntry
    {
        public int Ordinal { get; set; }
        public string FieldName { get; set; }
        public string MacroType { get; set; }
        public string ExtraArgs { get; set; }
    }

    public class ProjectSymbolTable
    {
        public Dictionary<string, CppClassModel> Classes { get; private set; }
        public HashSet<string> StructNames { get; private set; }
        public HashSet<string> EnumNames { get; private set; }
        public Dictionary<string, string> Typedefs { get; private set; }
        public Dictionary<string, CppMacroDefine> Macros { get; private set; }
        public Dictionary<string, string> GlobalConstants { get; private set; }

        public Dictionary<string, string> GlobalConstantOwners { get; private set; }
        public Dictionary<string, string> GlobalVariableOwners { get; private set; }
        public Dictionary<string, string> GlobalVariableTypes { get; private set; }
        public Dictionary<string, string> FreeFunctionOwners { get; private set; }
        public Dictionary<string, List<CppMethodModel>> FreeFunctionModels { get; private set; }
        public Dictionary<string, string> UnscopedEnumMembers { get; private set; }
        public Dictionary<string, string> CharArrayFieldSizes { get; private set; }
        public HashSet<string> FloatFieldNames { get; private set; }
        public HashSet<string> AllNamespaces { get; private set; }
        public Dictionary<string, HashSet<string>> ClassNamespaces { get; private set; }
        public Dictionary<string, string> OwnerNamespaces { get; private set; }

        public ProjectSymbolTable()
        {
            Classes = new Dictionary<string, CppClassModel>(StringComparer.Ordinal);
            StructNames = new HashSet<string>(StringComparer.Ordinal);
            EnumNames = new HashSet<string>(StringComparer.Ordinal);
            Typedefs = new Dictionary<string, string>(StringComparer.Ordinal);
            Macros = new Dictionary<string, CppMacroDefine>(StringComparer.Ordinal);
            GlobalConstants = new Dictionary<string, string>(StringComparer.Ordinal);

            GlobalConstantOwners = new Dictionary<string, string>(StringComparer.Ordinal);
            GlobalVariableOwners = new Dictionary<string, string>(StringComparer.Ordinal);
            GlobalVariableTypes = new Dictionary<string, string>(StringComparer.Ordinal);
            FreeFunctionOwners = new Dictionary<string, string>(StringComparer.Ordinal);
            FreeFunctionModels = new Dictionary<string, List<CppMethodModel>>(StringComparer.Ordinal);
            UnscopedEnumMembers = new Dictionary<string, string>(StringComparer.Ordinal);
            CharArrayFieldSizes = new Dictionary<string, string>(StringComparer.Ordinal);
            FloatFieldNames = new HashSet<string>(StringComparer.Ordinal);
            AllNamespaces = new HashSet<string>(StringComparer.Ordinal);
            ClassNamespaces = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
            OwnerNamespaces = new Dictionary<string, string>(StringComparer.Ordinal);
        }

        public static bool ShouldAttachConstantsToSingleClass(CppSourceUnit unit)
        {
            return unit != null
                && unit.Classes.Count == 1
                && unit.FreeFunctions.Count == 0
                && unit.GlobalVariables.Count == 0
                && unit.HoistedStructs.Count == 0;
        }

        public static string GetConstantOwnerName(CppSourceUnit unit)
        {
            if (unit == null) return string.Empty;
            if (ShouldAttachConstantsToSingleClass(unit))
                return CppTextUtils.SanitizeIdentifier(unit.Classes[0].Name);
            return CppTextUtils.MakeValidCSharpClassName(unit.StemName) + "Module";
        }

        public void RegisterUnit(CppSourceUnit unit)
        {
            if (unit == null) return;

            string unitNs = unit.TargetNamespace ?? string.Empty;
            if (!string.IsNullOrWhiteSpace(unitNs))
                AllNamespaces.Add(unitNs);

            string constOwner = GetConstantOwnerName(unit);
            string moduleName = CppTextUtils.MakeValidCSharpClassName(unit.StemName) + "Module";
            if (!string.IsNullOrWhiteSpace(unitNs))
            {
                if (!string.IsNullOrEmpty(constOwner)) OwnerNamespaces[constOwner] = unitNs;
                OwnerNamespaces[moduleName] = unitNs;
            }

            foreach (var macro in unit.Macros)
            {
                if (!string.IsNullOrEmpty(macro.Name))
                {
                    if (!Macros.ContainsKey(macro.Name))
                        Macros[macro.Name] = macro;
                    if (!macro.IsFunctionLike && !string.IsNullOrEmpty(constOwner))
                        GlobalConstantOwners[macro.Name] = constOwner;
                }
            }

            foreach (var td in unit.Typedefs)
            {
                if (!string.IsNullOrEmpty(td.Alias))
                    Typedefs[td.Alias] = td.UnderlyingCppType;
            }

            foreach (var en in unit.Enums)
            {
                if (!string.IsNullOrEmpty(en.Name))
                {
                    EnumNames.Add(en.Name);
                    if (!string.IsNullOrWhiteSpace(unitNs))
                        OwnerNamespaces[CppTextUtils.SanitizeIdentifier(en.Name)] = unitNs;
                    if (!en.IsEnumClass)
                    {
                        foreach (var m in en.Members)
                        {
                            if (!string.IsNullOrEmpty(m.Name))
                                UnscopedEnumMembers[m.Name] = CppTextUtils.SanitizeIdentifier(en.Name) + "." + CppTextUtils.SanitizeIdentifier(m.Name);
                        }
                    }
                }
            }

            foreach (var c in unit.GlobalConstants)
            {
                if (!string.IsNullOrEmpty(c.Name))
                {
                    GlobalConstants[c.Name] = c.CppType;
                    if (!string.IsNullOrEmpty(constOwner))
                        GlobalConstantOwners[c.Name] = constOwner;
                }
            }

            foreach (var gv in unit.GlobalVariables)
            {
                if (!string.IsNullOrEmpty(gv.Name))
                {
                    GlobalVariableOwners[gv.Name] = moduleName;
                    if (!string.IsNullOrEmpty(gv.CppType))
                        GlobalVariableTypes[gv.Name] = gv.CppType;
                }
            }

            foreach (var fn in unit.FreeFunctions)
            {
                if (!string.IsNullOrEmpty(fn.Name))
                {
                    FreeFunctionOwners[fn.Name] = moduleName;
                    List<CppMethodModel> fnList;
                    if (!FreeFunctionModels.TryGetValue(fn.Name, out fnList))
                    {
                        fnList = new List<CppMethodModel>();
                        FreeFunctionModels[fn.Name] = fnList;
                    }
                    if (!fnList.Contains(fn))
                        fnList.Add(fn);
                }
            }

            foreach (var cls in unit.Classes)
            {
                RegisterClassRecursive(cls, string.Empty, unitNs);
            }

            foreach (var hoisted in unit.HoistedStructs)
            {
                RegisterClassRecursive(hoisted, moduleName, unitNs);
            }
        }

        private void RegisterClassRecursive(CppClassModel cls, string parentQualifier, string unitNamespace)
        {
            if (cls == null || string.IsNullOrEmpty(cls.Name)) return;

            Classes[cls.Name] = cls;
            if (!string.IsNullOrWhiteSpace(unitNamespace))
            {
                HashSet<string> nsSet;
                if (!ClassNamespaces.TryGetValue(cls.Name, out nsSet))
                {
                    nsSet = new HashSet<string>(StringComparer.Ordinal);
                    ClassNamespaces[cls.Name] = nsSet;
                }
                nsSet.Add(unitNamespace);
                OwnerNamespaces[cls.Name] = unitNamespace;
            }
            if (cls.IsStruct)
                StructNames.Add(cls.Name);

            string qualPrefix = string.IsNullOrEmpty(parentQualifier) ? cls.Name : (parentQualifier + "." + cls.Name);

            foreach (var f in cls.Fields)
            {
                if (string.IsNullOrEmpty(f.Name)) continue;
                string baseCpp = Regex.Replace(f.CppType ?? string.Empty, @"\bconst\b", "").Trim();
                if (f.ArrayDimensions.Count == 1 && (baseCpp == "char" || baseCpp == "wchar_t" || baseCpp == "TCHAR"))
                {
                    if (!string.IsNullOrWhiteSpace(f.ArrayDimensions[0]) && !CharArrayFieldSizes.ContainsKey(f.Name))
                        CharArrayFieldSizes[f.Name] = f.ArrayDimensions[0].Trim();
                }
                else if (f.ArrayDimensions.Count == 0 && !f.IsPointer && (baseCpp == "float" || baseCpp == "FLOAT"))
                {
                    FloatFieldNames.Add(f.Name);
                }
            }

            foreach (var en in cls.NestedEnums)
            {
                if (!string.IsNullOrEmpty(en.Name))
                {
                    EnumNames.Add(en.Name);
                    if (!string.IsNullOrWhiteSpace(unitNamespace))
                        OwnerNamespaces[qualPrefix + "." + CppTextUtils.SanitizeIdentifier(en.Name)] = unitNamespace;
                    if (!en.IsEnumClass)
                    {
                        foreach (var m in en.Members)
                        {
                            if (!string.IsNullOrEmpty(m.Name) && !UnscopedEnumMembers.ContainsKey(m.Name))
                                UnscopedEnumMembers[m.Name] = qualPrefix + "." + CppTextUtils.SanitizeIdentifier(en.Name) + "." + CppTextUtils.SanitizeIdentifier(m.Name);
                        }
                    }
                }
            }

            foreach (var nested in cls.NestedTypes)
            {
                RegisterClassRecursive(nested, qualPrefix, unitNamespace);
            }
        }

        public bool IsKnownStruct(string typeName, CppClassModel currentClass)
        {
            if (string.IsNullOrEmpty(typeName)) return false;
            string clean = typeName.Trim();
            if (StructNames.Contains(clean)) return true;

            if (currentClass != null)
            {
                foreach (var n in currentClass.NestedTypes)
                {
                    if (string.Equals(n.Name, clean, StringComparison.Ordinal) && n.IsStruct)
                        return true;
                }
            }
            return false;
        }

        public string FindCharArraySize(string fieldName, CppClassModel currentClass)
        {
            if (string.IsNullOrEmpty(fieldName)) return null;

            if (currentClass != null)
            {
                string localSize = FindCharArraySizeInClassHierarchy(currentClass, fieldName);
                if (!string.IsNullOrEmpty(localSize)) return localSize;
            }

            string globalSize;
            if (CharArrayFieldSizes.TryGetValue(fieldName, out globalSize))
                return globalSize;

            return null;
        }

        private string FindCharArraySizeInClassHierarchy(CppClassModel cls, string fieldName)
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
                    if (string.Equals(f.Name, fieldName, StringComparison.Ordinal) && f.ArrayDimensions.Count == 1)
                    {
                        string baseCpp = Regex.Replace(f.CppType ?? string.Empty, @"\bconst\b", "").Trim();
                        if ((baseCpp == "char" || baseCpp == "wchar_t" || baseCpp == "TCHAR") && !string.IsNullOrWhiteSpace(f.ArrayDimensions[0]))
                            return f.ArrayDimensions[0].Trim();
                    }
                }

                foreach (var nested in cur.NestedTypes)
                    queue.Enqueue(nested);

                foreach (var b in cur.BaseClasses)
                {
                    string cleanBase = b.Replace("::", ".");
                    int lt = cleanBase.IndexOf('<');
                    if (lt > 0) cleanBase = cleanBase.Substring(0, lt).Trim();
                    CppClassModel baseCls;
                    if (Classes.TryGetValue(cleanBase, out baseCls))
                        queue.Enqueue(baseCls);
                }
            }
            return null;
        }

        public bool IsFloatField(string fieldName, CppClassModel currentClass)
        {
            if (string.IsNullOrEmpty(fieldName)) return false;

            if (currentClass != null)
            {
                var visited = new HashSet<string>(StringComparer.Ordinal);
                var queue = new Queue<CppClassModel>();
                queue.Enqueue(currentClass);
                while (queue.Count > 0)
                {
                    var cur = queue.Dequeue();
                    if (cur == null || !visited.Add(cur.Name)) continue;
                    foreach (var f in cur.Fields)
                    {
                        if (string.Equals(f.Name, fieldName, StringComparison.Ordinal))
                        {
                            string baseCpp = Regex.Replace(f.CppType ?? string.Empty, @"\bconst\b", "").Trim();
                            return f.ArrayDimensions.Count == 0 && !f.IsPointer && (baseCpp == "float" || baseCpp == "FLOAT");
                        }
                    }
                    foreach (var n in cur.NestedTypes) queue.Enqueue(n);
                    foreach (var b in cur.BaseClasses)
                    {
                        CppClassModel baseCls;
                        if (Classes.TryGetValue(b.Replace("::", "."), out baseCls))
                            queue.Enqueue(baseCls);
                    }
                }
            }

            return FloatFieldNames.Contains(fieldName);
        }

        public bool IsReferencePointerField(string fieldName, CppClassModel currentClass)
        {
            if (string.IsNullOrEmpty(fieldName)) return false;

            if (currentClass != null)
            {
                foreach (var f in currentClass.Fields)
                {
                    if (string.Equals(f.Name, fieldName, StringComparison.Ordinal) && f.IsPointer && !f.IsAllocatedAsArray)
                        return true;
                }
            }

            foreach (var kv in Classes)
            {
                foreach (var f in kv.Value.Fields)
                {
                    if (string.Equals(f.Name, fieldName, StringComparison.Ordinal) && f.IsPointer && !f.IsAllocatedAsArray)
                    {
                        string elem = (f.CppType ?? string.Empty).TrimEnd('*').Trim();
                        if (!StructNames.Contains(elem) && !CppTypeMapper.IsKnownPrimitiveName(elem))
                            return true;
                    }
                }
            }
            return false;
        }

        public string GetMethodReturnCppType(CppClassModel cls, string methodName)
        {
            if (cls == null || string.IsNullOrEmpty(methodName)) return null;
            var visited = new HashSet<string>(StringComparer.Ordinal);
            var queue = new Queue<CppClassModel>();
            queue.Enqueue(cls);
            while (queue.Count > 0)
            {
                var cur = queue.Dequeue();
                if (cur == null || !visited.Add(cur.Name)) continue;
                foreach (var m in cur.Methods)
                {
                    if (string.Equals(m.Name, methodName, StringComparison.Ordinal))
                        return m.ReturnCppType;
                }
                foreach (var b in cur.BaseClasses)
                {
                    string cleanBase = b.Replace("::", ".");
                    int lt = cleanBase.IndexOf('<');
                    if (lt > 0) cleanBase = cleanBase.Substring(0, lt).Trim();
                    CppClassModel baseCls;
                    if (Classes.TryGetValue(cleanBase, out baseCls))
                        queue.Enqueue(baseCls);
                }
            }
            return null;
        }

        public bool HasMemberInHierarchy(CppClassModel cls, string memberName)
        {
            if (cls == null || string.IsNullOrEmpty(memberName)) return false;
            var visited = new HashSet<string>(StringComparer.Ordinal);
            var queue = new Queue<CppClassModel>();
            queue.Enqueue(cls);

            while (queue.Count > 0)
            {
                var cur = queue.Dequeue();
                if (cur == null || !visited.Add(cur.Name)) continue;

                foreach (var f in cur.Fields)
                    if (string.Equals(f.Name, memberName, StringComparison.Ordinal)) return true;
                foreach (var m in cur.Methods)
                    if (string.Equals(m.Name, memberName, StringComparison.Ordinal)) return true;
                foreach (var n in cur.NestedTypes)
                    if (string.Equals(n.Name, memberName, StringComparison.Ordinal)) return true;
                foreach (var en in cur.NestedEnums)
                    if (string.Equals(en.Name, memberName, StringComparison.Ordinal)) return true;

                foreach (var b in cur.BaseClasses)
                {
                    string cleanBase = b.Replace("::", ".");
                    int lt = cleanBase.IndexOf('<');
                    if (lt > 0) cleanBase = cleanBase.Substring(0, lt).Trim();
                    CppClassModel baseCls;
                    if (Classes.TryGetValue(cleanBase, out baseCls))
                        queue.Enqueue(baseCls);
                }
            }
            return false;
        }

        public static bool ParametersMatch(List<CppParameterModel> a, List<CppParameterModel> b)
        {
            if (a == null || b == null) return false;
            if (a.Count != b.Count) return false;
            for (int i = 0; i < a.Count; i++)
            {
                string ta = NormalizeParamSignatureType(a[i].CppType);
                string tb = NormalizeParamSignatureType(b[i].CppType);
                if (!string.Equals(ta, tb, StringComparison.Ordinal))
                    return false;
            }
            return true;
        }

        private static string NormalizeParamSignatureType(string cppType)
        {
            if (string.IsNullOrWhiteSpace(cppType)) return string.Empty;
            string t = Regex.Replace(cppType, @"\b(const|volatile|struct|class|enum)\b", " ");
            t = Regex.Replace(t, @"\s+", " ").Trim();
            t = t.Replace(" *", "*").Replace(" &", "&").Replace("::", ".");
            return t;
        }

        public bool HasVirtualMethodInBaseChain(CppClassModel cls, string methodName, List<CppParameterModel> methodParams)
        {
            if (cls == null || cls.BaseClasses.Count == 0) return false;

            var visited = new HashSet<string>(StringComparer.Ordinal);
            string nextBase = cls.BaseClasses[0];
            while (!string.IsNullOrEmpty(nextBase))
            {
                string cleanBase = nextBase.Replace("::", ".");
                int lt = cleanBase.IndexOf('<');
                if (lt > 0) cleanBase = cleanBase.Substring(0, lt).Trim();

                if (!visited.Add(cleanBase)) break;

                CppClassModel baseCls;
                if (!Classes.TryGetValue(cleanBase, out baseCls))
                    break;

                bool matchedByNameAndCount = false;
                bool anySameNameAndCount = false;
                foreach (var m in baseCls.Methods)
                {
                    if (string.Equals(m.Name, methodName, StringComparison.Ordinal)
                        && m.Parameters.Count == methodParams.Count)
                    {
                        anySameNameAndCount = true;
                        if (ParametersMatch(m.Parameters, methodParams))
                        {
                            return (m.IsVirtual || m.IsPureVirtual || m.IsOverride);
                        }
                        if (m.IsVirtual || m.IsPureVirtual || m.IsOverride)
                            matchedByNameAndCount = true;
                    }
                }
                if (matchedByNameAndCount && !anySameNameAndCount)
                    return true;

                nextBase = baseCls.BaseClasses.Count > 0 ? baseCls.BaseClasses[0] : null;
            }
            return false;
        }

        public bool HasUnimplementedAbstractMethods(CppClassModel cls)
        {
            if (cls == null) return false;

            var chain = new List<CppClassModel>();
            var visited = new HashSet<string>(StringComparer.Ordinal);
            CppClassModel cur = cls;
            while (cur != null && visited.Add(cur.Name))
            {
                chain.Add(cur);
                CppClassModel nextBase = null;
                if (cur.BaseClasses.Count > 0)
                {
                    string baseName = cur.BaseClasses[0].Replace("::", ".");
                    int lt = baseName.IndexOf('<');
                    if (lt > 0) baseName = baseName.Substring(0, lt).Trim();
                    Classes.TryGetValue(baseName, out nextBase);
                }
                cur = nextBase;
            }

            var pendingAbstract = new HashSet<string>(StringComparer.Ordinal);
            for (int i = chain.Count - 1; i >= 0; i--)
            {
                foreach (var m in chain[i].Methods)
                {
                    if (m.IsConstructor || m.IsDestructor) continue;
                    string sig = m.Name + "#" + m.Parameters.Count;
                    if (m.IsPureVirtual && !m.HasBody)
                        pendingAbstract.Add(sig);
                    else
                        pendingAbstract.Remove(sig);
                }
            }

            return pendingAbstract.Count > 0;
        }

        public bool IsPureVirtualInterface(CppClassModel cls)
        {
            if (cls == null) return false;
            foreach (var f in cls.Fields)
            {
                if (!f.IsStatic) return false;
            }
            bool hasPure = false;
            foreach (var m in cls.Methods)
            {
                if (m.IsConstructor || m.IsDestructor) continue;
                if (!m.IsPureVirtual || m.HasBody) return false;
                hasPure = true;
            }
            return hasPure;
        }

        public bool NeedsCompanionInterface(string className)
        {
            if (string.IsNullOrEmpty(className)) return false;
            CppClassModel targetCls;
            if (!Classes.TryGetValue(className, out targetCls) || !IsPureVirtualInterface(targetCls))
                return false;

            foreach (var kv in Classes)
            {
                var bc = kv.Value.BaseClasses;
                for (int i = 1; i < bc.Count; i++)
                {
                    string clean = CppTypeMapper.CleanQualifiedName(bc[i]);
                    int lt = clean.IndexOf('<');
                    if (lt > 0) clean = clean.Substring(0, lt).Trim();
                    if (string.Equals(clean, className, StringComparison.Ordinal))
                        return true;
                }
            }
            return false;
        }

        public List<CppMethodModel> LookupMethodCandidates(CppClassModel currentClass, string receiverTypeName, string methodName, int argCount)
        {
            var results = new List<CppMethodModel>();
            if (string.IsNullOrEmpty(methodName)) return results;

            CppClassModel startCls = null;
            if (!string.IsNullOrEmpty(receiverTypeName))
            {
                string cleanType = receiverTypeName.Trim();
                int lt = cleanType.IndexOf('<');
                if (lt > 0) cleanType = cleanType.Substring(0, lt).Trim();
                Classes.TryGetValue(cleanType, out startCls);
            }
            else
            {
                startCls = currentClass;
            }

            if (startCls != null)
            {
                var visited = new HashSet<string>(StringComparer.Ordinal);
                var queue = new Queue<CppClassModel>();
                queue.Enqueue(startCls);
                while (queue.Count > 0)
                {
                    var cur = queue.Dequeue();
                    if (cur == null || !visited.Add(cur.Name)) continue;
                    foreach (var m in cur.Methods)
                    {
                        if (!m.IsConstructor && !m.IsDestructor
                            && string.Equals(m.Name, methodName, StringComparison.Ordinal)
                            && m.Parameters.Count == argCount)
                        {
                            results.Add(m);
                        }
                    }
                    foreach (var b in cur.BaseClasses)
                    {
                        string cleanBase = CppTypeMapper.CleanQualifiedName(b);
                        int blt = cleanBase.IndexOf('<');
                        if (blt > 0) cleanBase = cleanBase.Substring(0, blt).Trim();
                        CppClassModel baseCls;
                        if (Classes.TryGetValue(cleanBase, out baseCls))
                            queue.Enqueue(baseCls);
                    }
                }
            }

            if (results.Count == 0 && string.IsNullOrEmpty(receiverTypeName))
            {
                List<CppMethodModel> freeList;
                if (FreeFunctionModels.TryGetValue(methodName, out freeList))
                {
                    foreach (var fn in freeList)
                    {
                        if (fn.Parameters.Count == argCount)
                            results.Add(fn);
                    }
                }
            }

            return results;
        }

        public bool HasDestructorInBaseChain(CppClassModel cls)
        {
            if (cls == null || cls.BaseClasses.Count == 0) return false;
            var visited = new HashSet<string>(StringComparer.Ordinal);
            string nextBase = cls.BaseClasses[0];
            while (!string.IsNullOrEmpty(nextBase))
            {
                string cleanBase = nextBase.Replace("::", ".");
                int lt = cleanBase.IndexOf('<');
                if (lt > 0) cleanBase = cleanBase.Substring(0, lt).Trim();
                if (!visited.Add(cleanBase)) break;

                CppClassModel baseCls;
                if (!Classes.TryGetValue(cleanBase, out baseCls))
                    break;

                foreach (var m in baseCls.Methods)
                {
                    if (m.IsDestructor) return true;
                }
                nextBase = baseCls.BaseClasses.Count > 0 ? baseCls.BaseClasses[0] : null;
            }
            return false;
        }
    }

    public class FileConversionResult
    {
        public string InputDescription { get; set; }
        public string OutputFilePath { get; set; }
        public string GeneratedCode { get; set; }
        public bool Success { get; set; }
        public string ErrorMessage { get; set; }
        public int TodoCount { get; set; }
        public List<string> Warnings { get; set; }

        public FileConversionResult()
        {
            Warnings = new List<string>();
        }
    }

    public class CompileDiagnostic
    {
        public string FilePath { get; set; }
        public string FileName { get; set; }
        public int Line { get; set; }
        public int Column { get; set; }
        public string ErrorCode { get; set; }
        public bool IsWarning { get; set; }
        public string Message { get; set; }
    }

    public class CompileCheckResult
    {
        public bool Executed { get; set; }
        public bool Succeeded { get; set; }
        public string CompilerUsed { get; set; }
        public int ErrorCount { get; set; }
        public int WarningCount { get; set; }
        public string ReportTxtPath { get; set; }
        public string ReportCsvPath { get; set; }
        public List<CompileDiagnostic> Diagnostics { get; set; }
        public Dictionary<string, int> ErrorCountsByCode { get; set; }

        public CompileCheckResult()
        {
            CompilerUsed = string.Empty;
            Diagnostics = new List<CompileDiagnostic>();
            ErrorCountsByCode = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        }
    }

    public class BatchConversionResult
    {
        public int TotalUnitsProcessed { get; set; }
        public int SucceededCount { get; set; }
        public int FailedCount { get; set; }
        public int TotalTodoCount { get; set; }
        public string OutputFolder { get; set; }
        public string GeneratedCsprojPath { get; set; }
        public string GeneratedSolutionPath { get; set; }
        public string RuntimeHelperPath { get; set; }
        public List<FileConversionResult> FileResults { get; set; }
        public CompileCheckResult CompileResult { get; set; }
        public TimeSpan Elapsed { get; set; }

        public BatchConversionResult()
        {
            FileResults = new List<FileConversionResult>();
        }
    }

    public class BatchProgressInfo
    {
        public int Percent { get; set; }
        public string Stage { get; set; }
        public string Message { get; set; }
    }
}
