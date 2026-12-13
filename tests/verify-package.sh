#!/usr/bin/env bash
set -euo pipefail

feed="$(realpath "${1:?Supply the local package directory}")"
version="${2:-0.1.0-preview.chrome.160.1}"
root="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
package="Dottor.AspNetCore.Components.WebMCP"
temporary="$(mktemp -d)"
trap 'rm -rf -- "$temporary"' EXIT

python3 - "$feed" "$package" "$version" <<'PY'
import pathlib
import sys
import xml.etree.ElementTree as ET
import zipfile

feed, name, version = sys.argv[1:]
with zipfile.ZipFile(pathlib.Path(feed) / f"{name}.{version}.nupkg") as package:
    entries = set(package.namelist())
    expected = {
        f"lib/net10.0/{name}.dll", f"lib/net11.0/{name}.dll",
        f"lib/net10.0/{name}.xml", f"lib/net11.0/{name}.xml",
        f"analyzers/dotnet/cs/{name}.Generators.dll",
        "staticwebassets/webmcp.js", "staticwebassets/webmcp-ready.js", "README.md",
    }
    assert expected <= entries, expected - entries
    nuspec = ET.fromstring(package.read(f"{name}.nuspec"))
    dependencies = {item.attrib["id"] for item in nuspec.findall(".//{*}dependency")}
    assert dependencies == {"Microsoft.AspNetCore.Components.Web"}, dependencies

with zipfile.ZipFile(pathlib.Path(feed) / f"{name}.{version}.snupkg") as symbols:
    count = sum(item.endswith(".pdb") for item in symbols.namelist())
    assert count == 2, count
PY

mkdir "$temporary/consumer"
cp "$root"/PackageConsumer/{Consumer.csproj,Program.cs,Counter.razor,ConsumerJsonContext.cs} "$temporary/consumer"
cp "$root"/../global.json "$temporary"
cat > "$temporary/NuGet.Config" <<CONFIG
<configuration>
  <packageSources>
    <clear />
    <add key="local-preview" value="$feed" />
    <add key="nuget.org" value="https://api.nuget.org/v3/index.json" />
  </packageSources>
  <packageSourceMapping>
    <packageSource key="local-preview"><package pattern="$package" /></packageSource>
    <packageSource key="nuget.org"><package pattern="Microsoft.*" /></packageSource>
  </packageSourceMapping>
</configuration>
CONFIG

# Keep the preview package fresh on every run while reusing downloaded dependencies.
package_cache="${NUGET_PACKAGES:-${HOME}/.nuget/packages}"
mkdir -p "$temporary/packages"
shopt -s nullglob
for cached in "$package_cache"/*; do
    if [[ -d "$cached" && "${cached##*/}" != "${package,,}" ]]; then
        ln -s "$cached" "$temporary/packages/${cached##*/}"
    fi
done
export NUGET_PACKAGES="$temporary/packages"
cd "$temporary/consumer"
dotnet restore -p:WebMcpPackageVersion="$version"
for framework in net10.0 net11.0; do
    dotnet run -c Release -f "$framework" --no-restore -p:WebMcpPackageVersion="$version"
done
