<#
.SYNOPSIS
  swmcp 10.C diagnostic pass: measures, through the add-in only (its operations and api.call, never a separate COM
  client), what SOLIDWORKS answers for the reference calls file.references and file.where_used are built on, and how
  long each takes. It makes its own fixtures in a new folder under %LOCALAPPDATA%\solidworks-mcp\live-scratch, writes
  nothing anywhere else, closes what it opened, and never ends SOLIDWORKS. It refuses to start while a document is open
  or a dialog is up.
.OUTPUTS
  probe.json and probe.txt in its folder: every call, its arguments, what it returned and how long it took.
.PARAMETER Copies
  How many copies of the sub-assembly and of the plate to time GetDocumentDependencies2 and VersionHistory on.
#>
param([int] $Copies = 200)
$ErrorActionPreference = 'Stop'

$running = @(Get-Process -Name SLDWORKS -ErrorAction SilentlyContinue)
if ($running.Count -ne 1) { Write-Host "REFUSED: expected exactly one SOLIDWORKS, found $($running.Count)"; exit 3 }
$pipe = [System.IO.Pipes.NamedPipeClientStream]::new('.', "solidworks-mcp-$($running[0].Id)", [System.IO.Pipes.PipeDirection]::InOut)
$pipe.Connect(5000)
$utf8 = [System.Text.UTF8Encoding]::new($false)
$reader = [System.IO.StreamReader]::new($pipe, $utf8)
$writer = [System.IO.StreamWriter]::new($pipe, $utf8)
$writer.NewLine = "`n"
$writer.AutoFlush = $true
$script:nextId = 0
$script:log = [System.Collections.Generic.List[object]]::new()

function Send-Request([string] $Method, [hashtable] $Params = @{}, [int] $DeadlineMs = 120000) {
    $id = ++$script:nextId
    $writer.WriteLine((@{ jsonrpc = '2.0'; id = $id; method = $Method; params = $Params; deadline_ms = $DeadlineMs } | ConvertTo-Json -Compress -Depth 10))
    while ($true) {
        $line = $reader.ReadLine()
        if ($null -eq $line) { throw "the add-in closed the connection" }
        $msg = $line | ConvertFrom-Json -Depth 50
        if ($null -eq $msg.PSObject.Properties['id']) { continue }
        if ($null -eq $msg.id -and $msg.PSObject.Properties['error']) { throw "refused: $($msg.error.data.message)" }
        if ($msg.id -ne $id) { continue }
        return $msg
    }
}

function Invoke-Addin([string] $Method, [hashtable] $Params = @{}) {
    $msg = Send-Request $Method $Params
    if ($msg.PSObject.Properties['error']) { throw "$Method failed: $($msg.error.data.code): $($msg.error.data.message)" }
    return $msg.result
}

# One measurement: api.call, recorded whatever it answers; returns the result (or $null on an error).
function Measure-Call([string] $Name, [string] $Target, [string] $Member, [object[]] $CallArgs, [string] $Document = $null) {
    $p = @{ target = $Target; member = $Member; args = @($CallArgs); rebuild = $false }
    if ($Document) { $p.document = $Document }
    $msg = Send-Request 'api.call' $p
    $entry = [ordered]@{ name = $Name; target = $Target; document = $Document; member = $Member; args = @($CallArgs) }
    if ($msg.PSObject.Properties['error']) {
        $entry.error = "$($msg.error.data.code): $($msg.error.data.message)"
        $script:log.Add($entry)
        Write-Host ("{0}: ERROR {1}" -f $Name, $entry.error)
        return $null
    }
    $entry.ms = $msg.result.duration_ms
    $entry.result = $msg.result.result
    $entry.out = $msg.result.out
    $script:log.Add($entry)
    Write-Host ("{0}: {1} ms: {2} {3}" -f $Name, $entry.ms, ($entry.result | ConvertTo-Json -Compress -Depth 5), ($entry.out | ConvertTo-Json -Compress -Depth 5))
    return $msg.result
}

function Note([string] $Name, $Value) {
    $script:log.Add([ordered]@{ name = $Name; note = $Value })
    Write-Host ("{0}: {1}" -f $Name, ($Value | ConvertTo-Json -Compress -Depth 5))
}

# A saved block, x by y by z mm, made with the ordinary operations (no diag operation, so diagnostics may be off).
function New-Block([string] $Path, [double] $X, [double] $Y, [double] $Z) {
    $null = Invoke-Addin 'document.new' @{ type = 'part'; path = $Path }
    $made = Invoke-Addin 'sketch.create' @{ document = $Path; on = 'front'; rectangles = @(@{ id = 'r'; corner1 = @{ x = 0; y = 0 }; corner2 = @{ x = $X; y = $Y } }) }
    $null = Invoke-Addin 'feature.extrude' @{ document = $Path; sketch = $made.sketch.name; end = 'blind'; depth_mm = $Z }
    $null = Invoke-Addin 'document.save' @{ document = $Path }
}

function Open-Documents { return @((Invoke-Addin 'addin.state').documents | ForEach-Object { if ($_.path) { $_.path } else { "(unsaved) $($_.title)" } }) }

# Close everything open. A component loaded only because an assembly uses it has no window and refuses to close on its
# own; it goes when its assembly does, so try each document and repeat until nothing is left.
function Close-AllDocuments {
    for ($pass = 0; $pass -lt 4; $pass++) {
        $open = @((Invoke-Addin 'addin.state').documents | ForEach-Object { if ($_.path) { $_.path } else { $_.title } })
        if ($open.Count -eq 0) { return }
        foreach ($d in $open) { $null = Send-Request 'document.close' @{ document = $d; discard = $true } }
    }
    $left = @(Open-Documents)
    if ($left.Count -gt 0) { throw "documents still open after closing: $($left -join ', ')" }
}

$hello = Invoke-Addin 'session.hello' @{ protocol_version = 30; client_version = 'reference-probe-10c' }
# The registered add-in is whichever build ran last; the probe needs only operations every add-in from protocol 30 on has.
if ([int]$hello.protocol_version -lt 30) { Write-Host "REFUSED: the registered add-in speaks protocol $($hello.protocol_version); the probe needs 30 or later"; exit 3 }
$state = Invoke-Addin 'addin.state'
if (@($state.documents).Count -gt 0) { Write-Host "REFUSED: close every document first ($(@($state.documents).Count) open)"; exit 3 }
if ($state.dialog) { Write-Host "REFUSED: a dialog is open in SOLIDWORKS: $($state.dialog.title)"; exit 3 }
Note 'solidworks' "$($hello.sw_revision), add-in $($hello.addin_version), protocol $($hello.protocol_version)"
$eventsFrom = [long]((Invoke-Addin 'addin.events').events | Select-Object -Last 1).seq

$root = Join-Path $env:LOCALAPPDATA ("solidworks-mcp\live-scratch\reference-probe-" + (Get-Date -Format 'yyyyMMdd-HHmmss'))
New-Item -ItemType Directory -Path $root, "$root\moved\parts", "$root\many" | Out-Null
$plate = "$root\plate.SLDPRT"; $sub = "$root\sub.SLDASM"; $top = "$root\top.SLDASM"; $drawing = "$root\plate.SLDDRW"; $derived = "$root\derived.SLDPRT"
$asm = "$root\moved\asm.SLDASM"; $p = "$root\moved\parts\p.SLDPRT"; $broken = "$root\broken.SLDPRT"

# Fixtures: a plate, an assembly of it, an assembly of that, a drawing of the plate, a part derived from the plate, and
# an assembly whose part sits in a subfolder (to be made missing, then substituted).
New-Block $plate 60 40 20
$null = Invoke-Addin 'document.new' @{ type = 'assembly'; path = $sub }
$null = Invoke-Addin 'assembly.insert' @{ document = $sub; path = $plate }
$null = Invoke-Addin 'document.save' @{ document = $sub }
$null = Invoke-Addin 'document.new' @{ type = 'assembly'; path = $top }
$null = Invoke-Addin 'assembly.insert' @{ document = $top; path = $sub }
$null = Invoke-Addin 'document.save' @{ document = $top }
$null = Invoke-Addin 'document.new' @{ type = 'drawing'; path = $drawing; sheet = @{ size = 'a3'; orientation = 'landscape'; scale = @{ numerator = 1; denominator = 1 }; projection = 'third_angle' } }
$null = Invoke-Addin 'view.create' @{ document = $drawing; model = $plate; orientation = 'front'; at = @{ x = 150; y = 150 } }
$null = Invoke-Addin 'document.save' @{ document = $drawing }
$null = Invoke-Addin 'document.new' @{ type = 'part'; path = $derived }
$insert = Measure-Call 'insert_part3' 'document' 'InsertPart3' @($plate, 1, '') $derived
$null = Invoke-Addin 'document.save' @{ document = $derived }
New-Block $p 10 10 10
$null = Invoke-Addin 'document.new' @{ type = 'assembly'; path = $asm }
$null = Invoke-Addin 'assembly.insert' @{ document = $asm; path = $p }
$null = Invoke-Addin 'document.save' @{ document = $asm }
Set-Content -Path $broken -Value 'not a SOLIDWORKS file' -Encoding ascii
Close-AllDocuments
Note 'fixtures' @{ root = $root; open_after_close = @(Open-Documents) }

# 1. Closed files: GetDocumentDependencies2 in every combination, VersionHistory, and whether either opens anything.
foreach ($file in $top, $sub, $drawing, $derived, $plate, $asm, $broken) {
    $name = Split-Path $file -Leaf
    foreach ($traverse in $false, $true) {
        foreach ($search in $false, $true) {
            $null = Measure-Call "deps2 $name traverse=$traverse search=$search" 'app' 'GetDocumentDependencies2' @($file, $traverse, $search, $false)
        }
    }
    $null = Measure-Call "deps2 $name readonly_info" 'app' 'GetDocumentDependencies2' @($file, $false, $false, $true)
    $null = Measure-Call "version_history $name" 'app' 'VersionHistory' @($file)
}
$null = Measure-Call 'latest_supported_version' 'app' 'GetLatestSupportedFileVersion' @()
Note 'open_after_closed_reads' @(Open-Documents)

# 2. Open documents: in-memory dependencies and external references, against the same file read from disk.
$null = Invoke-Addin 'document.open' @{ path = $top }
foreach ($args3 in @(@($false, $false, $false), @($false, $true, $false), @($true, $true, $false))) {
    $null = Measure-Call "doc deps2 top $($args3 -join ',')" 'document' 'GetDependencies2' $args3 $top
}
$null = Measure-Call 'doc ext.deps top' 'document' 'Extension.GetDependencies' @($false, $true, $false, $true, $false) $top
$null = Measure-Call 'app deps2 of open top' 'app' 'GetDocumentDependencies2' @($top, $false, $false, $false)
$null = Measure-Call 'ext refs count top' 'document' 'Extension.ListExternalFileReferencesCount' @() $top
$null = Invoke-Addin 'document.close' @{ document = $top; discard = $true }

$null = Invoke-Addin 'document.open' @{ path = $derived }
$null = Measure-Call 'doc deps2 derived' 'document' 'GetDependencies2' @($false, $true, $false) $derived
$null = Measure-Call 'ext refs count derived' 'document' 'Extension.ListExternalFileReferencesCount' @() $derived
$null = Measure-Call 'ext refs derived' 'document' 'Extension.ListExternalFileReferences' @($null, $null, $null, $null, $null, $null, $null, 0, '') $derived
$null = Measure-Call 'ext refs2 derived' 'document' 'Extension.ListExternalFileReferences2' @($null, $null, $null, $null, $null, $null, $null, $null, $null) $derived
$null = Measure-Call 'doc ext refs2 (IModelDoc2) derived' 'document' 'ListExternalFileReferences2' @($null, $null, $null, $null, $null, $null, $null) $derived
$tree = Invoke-Addin 'model.tree' @{ document = $derived }
foreach ($f in @($tree.features)) {
    $count = Measure-Call "feature ext count $($f.name) ($($f.type))" $f.name 'ListExternalFileReferencesCount' @() $derived
    if ($count -and $count.result -gt 0) {
        $null = Measure-Call "feature ext refs2 $($f.name)" $f.name 'ListExternalFileReferences2' @($null, $null, $null, $null, $null, $null, $null, 0, '') $derived
    }
}
$null = Invoke-Addin 'document.close' @{ document = $derived; discard = $true }

$null = Invoke-Addin 'document.open' @{ path = $drawing }
$null = Measure-Call 'doc deps2 drawing direct' 'document' 'GetDependencies2' @($false, $true, $false) $drawing
$null = Measure-Call 'doc deps2 drawing traversed' 'document' 'GetDependencies2' @($true, $true, $false) $drawing
$null = Invoke-Addin 'document.close' @{ document = $drawing; discard = $true }

# 3. Missing, then substituted: the part renamed away, then moved beside the assembly.
Rename-Item -Path $p -NewName 'p.away'
$null = Measure-Call 'deps2 asm missing stored' 'app' 'GetDocumentDependencies2' @($asm, $false, $false, $false)
$null = Measure-Call 'deps2 asm missing resolved' 'app' 'GetDocumentDependencies2' @($asm, $false, $true, $false)
Move-Item -Path "$root\moved\parts\p.away" -Destination "$root\moved\p.SLDPRT"
$null = Measure-Call 'deps2 asm substituted stored' 'app' 'GetDocumentDependencies2' @($asm, $false, $false, $false)
$null = Measure-Call 'deps2 asm substituted resolved' 'app' 'GetDocumentDependencies2' @($asm, $false, $true, $false)
$opened = Invoke-Addin 'document.open' @{ path = $asm }
Note 'open asm substituted' @{ missing = $opened.missing; substituted = $opened.substituted; warnings = $opened.warnings }
$null = Measure-Call 'doc deps2 asm substituted search=false' 'document' 'GetDependencies2' @($false, $false, $false) $asm
$null = Measure-Call 'doc deps2 asm substituted search=true' 'document' 'GetDependencies2' @($false, $true, $false) $asm
$null = Measure-Call 'app deps2 of open asm substituted' 'app' 'GetDocumentDependencies2' @($asm, $false, $false, $false)
Close-AllDocuments

# 4. Time per file: GetDocumentDependencies2 (no traverse, no search) and VersionHistory over copies on disk.
foreach ($kind in @(@{ name = 'sub'; from = $sub; ext = '.SLDASM' }, @{ name = 'plate'; from = $plate; ext = '.SLDPRT' })) {
    $files = 1..$Copies | ForEach-Object { $f = "$root\many\$($kind.name)-$_$($kind.ext)"; Copy-Item $kind.from $f; $f }
    $deps = [System.Collections.Generic.List[long]]::new(); $hist = [System.Collections.Generic.List[long]]::new()
    $clock = [System.Diagnostics.Stopwatch]::StartNew()
    foreach ($f in $files) {
        $deps.Add((Invoke-Addin 'api.call' @{ target = 'app'; member = 'GetDocumentDependencies2'; args = @($f, $false, $false, $false); rebuild = $false }).duration_ms)
        $hist.Add((Invoke-Addin 'api.call' @{ target = 'app'; member = 'VersionHistory'; args = @($f); rebuild = $false }).duration_ms)
    }
    $wall = $clock.ElapsedMilliseconds
    $d = $deps | Measure-Object -Average -Maximum; $h = $hist | Measure-Object -Average -Maximum
    Note "timing $($kind.name) x$Copies" @{ deps_mean_ms = [math]::Round($d.Average, 2); deps_max_ms = $d.Maximum; history_mean_ms = [math]::Round($h.Average, 2); history_max_ms = $h.Maximum; wall_ms_both_calls_with_pipe = $wall }
}

# 5. What SOLIDWORKS showed meanwhile, and that nothing is left open.
$events = @((Invoke-Addin 'addin.events' @{ after_seq = $eventsFrom }).events | Where-Object { $_.kind -like 'dialog.*' })
Note 'dialog events' @($events | ForEach-Object { "$($_.kind): $($_.data.title)" })
Note 'open at the end' @(Open-Documents)
$state = Invoke-Addin 'addin.state'
Note 'dialog at the end' $state.dialog

$script:log | ConvertTo-Json -Depth 12 | Set-Content -Path "$root\probe.json" -Encoding utf8
$script:log | ForEach-Object { if ($_.Contains('note')) { "$($_.name): $($_.note | ConvertTo-Json -Compress -Depth 6)" } elseif ($_.Contains('error')) { "$($_.name): ERROR $($_.error)" } else { "$($_.name): $($_.ms) ms: $($_.result | ConvertTo-Json -Compress -Depth 6) out $($_.out | ConvertTo-Json -Compress -Depth 6)" } } | Set-Content -Path "$root\probe.txt" -Encoding utf8
$pipe.Dispose()
Write-Host "probe written to $root\probe.json and probe.txt"
