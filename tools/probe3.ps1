param([string]$cmd, [string]$argsJson = "{}", [int]$port = 49517)
$PSDefaultParameterValues['*:Encoding'] = 'utf8'
$t = New-Object System.Net.Sockets.TcpClient
$t.Connect("127.0.0.1", $port)
$t.NoDelay = $true
$s = $t.GetStream()
$w = New-Object System.IO.StreamWriter($s, (New-Object System.Text.UTF8Encoding($false)))
$w.AutoFlush = $true
$r = New-Object System.IO.StreamReader($s, (New-Object System.Text.UTF8Encoding($false)))
$w.WriteLine('{"id":1,"cmd":"' + $cmd + '","args":' + $argsJson + '}')
$resp = $r.ReadLine()
$t.Close()
Write-Output $resp