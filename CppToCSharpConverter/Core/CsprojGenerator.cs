using System;
using System.Collections.Generic;
using System.IO;
using System.Security;
using System.Text;

namespace CppToCSharpConverter.Core
{
    public static class CsprojGenerator
    {
        public static string GenerateNet48Csproj(string outputFolder, string projectName, string rootNamespace, List<string> generatedCsFiles, bool isExecutable, string startupObject = null)
        {
            string safeProjName = CppTextUtils.MakeValidCSharpClassName(projectName);
            string projectGuid = "{" + Guid.NewGuid().ToString().ToUpperInvariant() + "}";
            string outputType = isExecutable ? "Exe" : "Library";

            var sb = new StringBuilder(4096);
            sb.AppendLine("<?xml version=\"1.0\" encoding=\"utf-8\"?>");
            sb.AppendLine("<Project ToolsVersion=\"15.0\" xmlns=\"http://schemas.microsoft.com/developer/msbuild/2003\">");
            sb.AppendLine("  <Import Project=\"$(MSBuildExtensionsPath)\\$(MSBuildToolsVersion)\\Microsoft.Common.props\" Condition=\"Exists('$(MSBuildExtensionsPath)\\$(MSBuildToolsVersion)\\Microsoft.Common.props')\" />");
            sb.AppendLine("  <PropertyGroup>");
            sb.AppendLine("    <Configuration Condition=\" '$(Configuration)' == '' \">Debug</Configuration>");
            sb.AppendLine("    <Platform Condition=\" '$(Platform)' == '' \">AnyCPU</Platform>");
            sb.AppendLine("    <ProjectGuid>" + projectGuid + "</ProjectGuid>");
            sb.AppendLine("    <OutputType>" + outputType + "</OutputType>");
            if (isExecutable && !string.IsNullOrWhiteSpace(startupObject))
                sb.AppendLine("    <StartupObject>" + SecurityElement.Escape(startupObject.Trim()) + "</StartupObject>");
            sb.AppendLine("    <AppDesignerFolder>Properties</AppDesignerFolder>");
            sb.AppendLine("    <RootNamespace>" + SecurityElement.Escape(rootNamespace) + "</RootNamespace>");
            sb.AppendLine("    <AssemblyName>" + SecurityElement.Escape(safeProjName) + "</AssemblyName>");
            sb.AppendLine("    <TargetFrameworkVersion>v4.8</TargetFrameworkVersion>");
            sb.AppendLine("    <FileAlignment>512</FileAlignment>");
            sb.AppendLine("    <Deterministic>true</Deterministic>");
            sb.AppendLine("    <LangVersion>7.3</LangVersion>");
            sb.AppendLine("  </PropertyGroup>");
            sb.AppendLine("  <PropertyGroup Condition=\" '$(Configuration)|$(Platform)' == 'Debug|AnyCPU' \">");
            sb.AppendLine("    <DebugSymbols>true</DebugSymbols>");
            sb.AppendLine("    <DebugType>full</DebugType>");
            sb.AppendLine("    <Optimize>false</Optimize>");
            sb.AppendLine("    <OutputPath>bin\\Debug\\</OutputPath>");
            sb.AppendLine("    <DefineConstants>DEBUG;TRACE</DefineConstants>");
            sb.AppendLine("    <ErrorReport>prompt</ErrorReport>");
            sb.AppendLine("    <WarningLevel>4</WarningLevel>");
            sb.AppendLine("  </PropertyGroup>");
            sb.AppendLine("  <PropertyGroup Condition=\" '$(Configuration)|$(Platform)' == 'Release|AnyCPU' \">");
            sb.AppendLine("    <DebugType>pdbonly</DebugType>");
            sb.AppendLine("    <Optimize>true</Optimize>");
            sb.AppendLine("    <OutputPath>bin\\Release\\</OutputPath>");
            sb.AppendLine("    <DefineConstants>TRACE</DefineConstants>");
            sb.AppendLine("    <ErrorReport>prompt</ErrorReport>");
            sb.AppendLine("    <WarningLevel>4</WarningLevel>");
            sb.AppendLine("  </PropertyGroup>");
            sb.AppendLine("  <ItemGroup>");
            sb.AppendLine("    <Reference Include=\"System\" />");
            sb.AppendLine("    <Reference Include=\"System.Core\" />");
            sb.AppendLine("    <Reference Include=\"System.Data\" />");
            sb.AppendLine("    <Reference Include=\"System.Data.DataSetExtensions\" />");
            sb.AppendLine("    <Reference Include=\"System.Xml\" />");
            sb.AppendLine("    <Reference Include=\"System.Xml.Linq\" />");
            sb.AppendLine("    <Reference Include=\"Microsoft.CSharp\" />");
            sb.AppendLine("  </ItemGroup>");
            sb.AppendLine("  <ItemGroup>");

            var sortedFiles = new List<string>(generatedCsFiles);
            sortedFiles.Sort(StringComparer.OrdinalIgnoreCase);

            foreach (var fullPath in sortedFiles)
            {
                string relPath = CppTextUtils.GetRelativePath(outputFolder, fullPath);
                sb.AppendLine("    <Compile Include=\"" + SecurityElement.Escape(relPath) + "\" />");
            }

            sb.AppendLine("  </ItemGroup>");
            sb.AppendLine("  <Import Project=\"$(MSBuildToolsPath)\\Microsoft.CSharp.targets\" />");
            sb.AppendLine("</Project>");

            string csprojPath = Path.Combine(outputFolder, safeProjName + ".csproj");
            File.WriteAllText(csprojPath, sb.ToString(), new UTF8Encoding(true));
            return csprojPath;
        }

        public static string GenerateSolution(string outputFolder, string csprojPath)
        {
            string projName = Path.GetFileNameWithoutExtension(csprojPath);
            string relProj = CppTextUtils.GetRelativePath(outputFolder, csprojPath);

            // Extract ProjectGuid from generated .csproj so .sln matches cleanly
            string content = File.ReadAllText(csprojPath);
            string projGuid = "{00000000-0000-0000-0000-000000000001}";
            int gStart = content.IndexOf("<ProjectGuid>", StringComparison.Ordinal);
            int gEnd = content.IndexOf("</ProjectGuid>", StringComparison.Ordinal);
            if (gStart >= 0 && gEnd > gStart)
            {
                projGuid = content.Substring(gStart + 13, gEnd - (gStart + 13)).Trim();
            }

            var sb = new StringBuilder();
            sb.AppendLine("Microsoft Visual Studio Solution File, Format Version 12.00");
            sb.AppendLine("# Visual Studio Version 17");
            sb.AppendLine("VisualStudioVersion = 17.0.31903.59");
            sb.AppendLine("MinimumVisualStudioVersion = 10.0.40219.1");
            sb.AppendLine("Project(\"{FAE04EC0-301F-11D3-BF4B-00C04F79EFBC}\") = \"" + projName + "\", \"" + relProj + "\", \"" + projGuid + "\"");
            sb.AppendLine("EndProject");
            sb.AppendLine("Global");
            sb.AppendLine("\tGlobalSection(SolutionConfigurationPlatforms) = preSolution");
            sb.AppendLine("\t\tDebug|Any CPU = Debug|Any CPU");
            sb.AppendLine("\t\tRelease|Any CPU = Release|Any CPU");
            sb.AppendLine("\tEndGlobalSection");
            sb.AppendLine("\tGlobalSection(ProjectConfigurationPlatforms) = postSolution");
            sb.AppendLine("\t\t" + projGuid + ".Debug|Any CPU.ActiveCfg = Debug|Any CPU");
            sb.AppendLine("\t\t" + projGuid + ".Debug|Any CPU.Build.0 = Debug|Any CPU");
            sb.AppendLine("\t\t" + projGuid + ".Release|Any CPU.ActiveCfg = Release|Any CPU");
            sb.AppendLine("\t\t" + projGuid + ".Release|Any CPU.Build.0 = Release|Any CPU");
            sb.AppendLine("\tEndGlobalSection");
            sb.AppendLine("\tGlobalSection(SolutionProperties) = preSolution");
            sb.AppendLine("\t\tHideSolutionNode = FALSE");
            sb.AppendLine("\tEndGlobalSection");
            sb.AppendLine("EndGlobal");

            string slnPath = Path.Combine(outputFolder, projName + ".sln");
            File.WriteAllText(slnPath, sb.ToString(), new UTF8Encoding(true));
            return slnPath;
        }
    }
}
