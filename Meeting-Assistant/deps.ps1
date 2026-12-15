$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
mkdir -Force packages|Out-Null
foreach($pair in 'Microsoft.Web.WebView2/1.0.3405.78','Newtonsoft.Json/13.0.3','NAudio.Core/2.2.1','NAudio.Wasapi/2.2.1','PdfPig/0.1.11','Microsoft.Bcl.HashCode/6.0.0','System.Memory/4.6.0','System.Buffers/4.6.0','System.Runtime.CompilerServices.Unsafe/6.1.0','System.Numerics.Vectors/4.6.0'){
 $id,$v=$pair.ToLower().Split('/')
 $dir="packages/$id-$v"
 if(Test-Path "$dir/ok"){continue}
 mkdir -Force $dir|Out-Null
 curl.exe --max-time 150 --retry 2 -fsSL "https://api.nuget.org/v3-flatcontainer/$id/$v/$id.$v.nupkg" -o "$dir.zip"
 if($LASTEXITCODE){throw $id}
 tar -xf "$dir.zip" -C $dir
 if($LASTEXITCODE){throw $id}
 Set-Content "$dir/ok" $v
}

