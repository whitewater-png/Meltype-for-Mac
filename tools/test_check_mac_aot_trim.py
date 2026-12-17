#!/usr/bin/env python3
# SPDX-License-Identifier: GPL-3.0-or-later
"""tools/check-mac-aot-settings.py の刈り込みの項目 (要件 117) のうち、Linux でも動く部分の自己テスト。

- csproj の読み分け (project_trim_problems): 今の Meltype.Mac.Native.csproj は問題なし。
  前の形 (条件なしの TrimmerRootAssembly)・警告を黙らせる設定は問題として出る。
- ビルドの記録の読み分け (trim_warnings): IL2xxx・IL3xxx の警告だけを拾い、同じ行は 1 つにする。
- ビルドの記録の問題 (build_log_problems): 警告があるとき、ネイティブのコードの生成が飛ばされたときに問題として出る。
ライブラリ (libMeltypeNative.dylib) を読む部分は Mac でしか動かない (ここでは呼ばない)。

使い方: python3 tools/test_check_mac_aot_trim.py
"""
import importlib.util
import pathlib

HERE = pathlib.Path(__file__).resolve().parent
spec = importlib.util.spec_from_file_location("check_mac_aot_settings", HERE / "check-mac-aot-settings.py")
tool = importlib.util.module_from_spec(spec)
spec.loader.exec_module(tool)

# 今の csproj: Mac では Core を根にせず、警告も黙らせていない
current = (HERE.parent / "src" / "Meltype.Mac.Native" / "Meltype.Mac.Native.csproj").read_text(encoding="utf-8")
assert tool.project_trim_problems(current) == [], tool.project_trim_problems(current)
assert tool.NOT_MAC_CONDITION in current, "csproj の条件の文字がツールと同じ"

# 前の形 (条件なし) は問題
old = """<Project Sdk="Microsoft.NET.Sdk">
  <ItemGroup>
    <TrimmerRootAssembly Include="Meltype.Core" />
  </ItemGroup>
</Project>"""
problems = tool.project_trim_problems(old)
assert len(problems) == 1 and "Meltype.Core" in problems[0], problems

# 条件が項目そのものに付いていても、Mac 以外の条件なら問題なし。別の条件 (Linux だけ、など) は問題
own = f"""<Project><ItemGroup><TrimmerRootAssembly Include="Meltype.Core" Condition="{tool.NOT_MAC_CONDITION}" /></ItemGroup></Project>"""
assert tool.project_trim_problems(own) == []
other = """<Project><ItemGroup Condition="'$(Configuration)' == 'Release'"><TrimmerRootAssembly Include="Meltype.Core" /></ItemGroup></Project>"""
assert len(tool.project_trim_problems(other)) == 1

# 警告を黙らせる設定
silenced = """<Project><PropertyGroup>
  <SuppressTrimAnalysisWarnings>true</SuppressTrimAnalysisWarnings>
  <NoWarn>$(NoWarn);IL2026;CS1591</NoWarn>
  <TrimmerSingleWarn>true</TrimmerSingleWarn>
  <EnableAotAnalyzer>false</EnableAotAnalyzer>
</PropertyGroup></Project>"""
assert len(tool.project_trim_problems(silenced)) == 4, tool.project_trim_problems(silenced)
harmless = """<Project><PropertyGroup><NoWarn>$(NoWarn);CS1591</NoWarn><TrimmerSingleWarn>false</TrimmerSingleWarn></PropertyGroup></Project>"""
assert tool.project_trim_problems(harmless) == []

# ビルドの記録: ILC の書き方 (Trim analysis warning / AOT analysis warning) と MSBuild の書き方の両方を拾い、最後のまとめの重複は 1 つにする
log = "\n".join([
    "  Determining projects to restore...",
    "ILC : Trim analysis warning IL2026: Meltype.Config.X.Y(): Using member 'Z' which has 'RequiresUnreferencedCode'",
    "/src/Exports.cs(10,5): AOT analysis warning IL3050: Meltype.Mac.Exports.Q(): Using member 'R'",
    "/src/A.cs(1,1): warning CS0168: The variable 'e' is declared but never used",
    "ILC : Trim analysis warning IL2026: Meltype.Config.X.Y(): Using member 'Z' which has 'RequiresUnreferencedCode'",
    "/src/B.cs(2,2): warning IL2075: 'this' argument does not satisfy 'DynamicallyAccessedMemberTypes.PublicProperties'",
    "Build succeeded.",
    "    3 Warning(s)",
])
found = tool.trim_warnings(log)
assert len(found) == 3, found
assert all("IL2" in line or "IL3" in line for line in found)
assert tool.trim_warnings("Build succeeded.\n    0 Warning(s)\n    0 Error(s)") == []

# ビルドの記録の問題 (build_log_problems): ネイティブのコードの生成が飛ばされた記録は、警告が 0 件でも問題として出る
clean = "  Generating native code\nBuild succeeded.\n    0 Warning(s)\n    0 Error(s)"
assert tool.build_log_problems(clean) == [], tool.build_log_problems(clean)
skipped = tool.build_log_problems("Build succeeded.\n    0 Warning(s)\n    0 Error(s)")
assert len(skipped) == 1 and "Generating native code" in skipped[0], skipped
warned = tool.build_log_problems("  Generating native code\n" + log)
assert len(warned) == 1 and "3 件" in warned[0], warned

print("PASS: check-mac-aot-settings.py の刈り込みの項目 (csproj・ビルドの記録の読み分けと問題)")
