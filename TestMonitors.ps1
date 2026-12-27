$ErrorActionPreference='Stop'
Add-Type -Path "$PSScriptRoot\bin\SessionAccess.dll"
function New-TestDisplay([string]$id,[int]$left,[int]$top=0){
 $e=[MonitorMap+Entry]::new();$e.Identity=$id;$e.Left=$left;$e.Top=$top;$e.Height=1080;return $e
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
$t.Number=4
$four=@($a,$b,$c,$t)
$r=New-TestDisplay 'far-right' 3840
$upper=New-TestDisplay 'upper' 0 -1440
$upper.Height=1440
$side=New-TestDisplay 'portrait' 2560 -479
$side.Height=1920
$checks=@(
 Confirm-Order single @($b) @() '1'
 Confirm-Order two @($b,$a) @() '2,1'
 Confirm-Order three @($c,$a,$b) @() '3,1,2'
 Confirm-Order stacked @($b,$t) @() '2,1'
 Confirm-Order disconnectLeft @($c,$b) $full '3,2'
 Confirm-Order disconnectTwo @($b) $full '2'
 Confirm-Order reconnect @($c,$b,$a) $full '3,2,1'
 Confirm-Order replacement @($t) $full '1'
 Confirm-Order fourCold @($t,$a,$b,$c) @() '4,1,2,3'
 Confirm-Order fourHorizontal @($r,$a,$b,$c) @() '4,1,2,3'
 Confirm-Order abovePrimary @($b,$side,$a,$upper) @() '2,3,1,4'
 Confirm-Order addFourth @($t,$a,$b,$c) $full '4,1,2,3'
 Confirm-Order addAtLeft @((New-TestDisplay 'new' -3600),$a,$b,$c) $full '4,1,2,3'
 Confirm-Order restart @($b,$t,$c,$a) $four '2,4,3,1'
 Confirm-Order fourMinusMiddle @($c,$t,$a) $four '3,4,1'
 Confirm-Order fourthAlone @($t) $four '4'
 Confirm-Order fourMinusTop @($b,$a,$c) $four '2,1,3'
 Confirm-Order fifthIgnored @($t,$a,$b,$c,$r) $four '4,1,2,3,0'
)
$checks|Format-Table
$checks|ConvertTo-Json | Set-Content "$PSScriptRoot\monitor-results.json" -Encoding utf8
