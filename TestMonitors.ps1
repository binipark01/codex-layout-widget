$ErrorActionPreference='Stop'
Add-Type -Path "$PSScriptRoot\bin\SessionAccess.dll"
function New-TestDisplay([string]$id,[int]$left,[int]$top=0){
 $e=[MonitorMap+Entry]::new();$e.Identity=$id;$e.Left=$left;$e.Top=$top;return $e
}
function Confirm-Order($label,[MonitorMap+Entry[]]$current,[MonitorMap+Entry[]]$saved,$expected){
 $got=[MonitorMap]::Resolve($current,$saved) -join ','
 if($expected -ne $got){throw "$label expected $expected got $got"}
 [pscustomobject]@{case=$label;result=$got;pass=$true}
}
$a=New-TestDisplay 'left' -1440
$b=New-TestDisplay 'middle' 0
$c=New-TestDisplay 'right' 1920
$t=New-TestDisplay 'top' 0 -1080
$a.Number=1;$b.Number=2;$c.Number=3
$full=@($a,$b,$c)
$checks=@(
 Confirm-Order single @($b) @() '1'
 Confirm-Order two @($b,$a) @() '2,1'
 Confirm-Order three @($c,$a,$b) @() '3,1,2'
 Confirm-Order stacked @($b,$t) @() '2,1'
 Confirm-Order disconnectLeft @($c,$b) $full '3,2'
 Confirm-Order disconnectTwo @($b) $full '2'
 Confirm-Order reconnect @($c,$b,$a) $full '3,2,1'
 Confirm-Order replacement @($t) $full '1'
 Confirm-Order moreThanThree @($t,$a,$b,$c) @() '2,1,3,0'
)
$checks|Format-Table
$checks|ConvertTo-Json | Set-Content "$PSScriptRoot\monitor-results.json" -Encoding utf8
