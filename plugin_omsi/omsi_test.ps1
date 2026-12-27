# OpenStalk Bridge - OMSI 2 eklenti testi
# OMSI 2'de bir otobüse bin, sonra omsi_test.bat'a çift tıkla.
# Üstte eklentinin gönderdiği değerler görünür; bu pencere öndeyken tuşlarla eklentiye komut gönderilir.
$ErrorActionPreference = "Stop"
try { [Console]::CursorVisible = $false } catch { }

$rx = New-Object System.Net.Sockets.UdpClient(4447)
$rx.Client.ReceiveTimeout = 60
$tx = New-Object System.Net.Sockets.UdpClient
$script:last = "-"
function Send([string]$s) { $b = [Text.Encoding]::ASCII.GetBytes($s); [void]$tx.Send($b, $b.Length, "127.0.0.1", 4448); $script:last = $s }
function Tap([string]$t) { Send "T:$t"; Start-Sleep -Milliseconds 150; Send "T:${t}_off"; $script:last = "T:$t" }

$keys = [ordered]@{
  "1" = @("Sol sinyal",           { Send "T:blinker_left_set" })
  "2" = @("Sağ sinyal",           { Send "T:blinker_right_set" })
  "3" = @("Sinyal kapat",         { Send "T:blinker_off" })
  "4" = @("Dörtlü",               { Tap "blinker_warn_toggle" })
  "5" = @("Park lambası",         { Send "T:kw_standlicht_toggle" })
  "6" = @("Kısa far",             { Send "T:kw_scheinwerfer_toggle" })
  "7" = @("Uzun far",             { Tap "kw_fernlicht_toggle" })
  "8" = @("Silecek aç/kapa",      { Send "T:kw_wipermode_up" })
  "9" = @("Silecek aralıklı",     { Send "T:cp_wischer_intervall_toggle" })
  "0" = @("Silecek hızlı",        { Send "T:cp_wischer_schnell_toggle" })
  "Y" = @("Silecek suyu",         { Tap "cp_wischer_wascher_button" })
  "H" = @("Korna",                { Send "H:horn:1"; Start-Sleep -Milliseconds 500; Send "H:horn:0" })
  "D" = @("Vites D",              { Tap "automatic_D" })
  "N" = @("Vites N",              { Tap "automatic_N" })
  "R" = @("Vites R",              { Tap "automatic_R" })
  "B" = @("El freni",             { Send "T:parking_brake_toggle" })
  "K" = @("Diz çökme düğmesi",    { Send "T:cp_kneeling_toggle" })
  "F" = @("Ön kapı",              { Tap "bus_doorfront0" })
  "A" = @("Arka kapı",            { Send "T:bus_dooraft" })
  "W" = @("Yazma testi: far anahtarı = kısa", { Send "V:cp_schluessel_rot=1" })
}
$show = @(
  @("Sinyal (0 yok, 1 sol, 2 sağ)", "lights_sw_blinker"), @("Dörtlü", "lights_sw_warnblinker"),
  @("Far anahtarı (0 / 0.5 / 1)", "cp_schluessel_rot"),   @("Uzun far", "lights_sw_fern"),
  @("Silecek açık", "cp_wischer_einaus_sw"),              @("Silecek aralıklı", "cp_wischer_intervall_sw"),
  @("Silecek hızlı", "cp_wischer_schnell_sw"),            @("Korna", "cockpit_hupe"),
  @("Vites R", "cockpit_gangR"), @("Vites N", "cockpit_gangN"), @("Vites D (2)", "cockpit_gang2"),
  @("El freni", "bremse_feststell"), @("Diz çökme düğmesi", "cp_kneeling_sw"), @("Diz çökme aktif", "bremse_kneeling"),
  @("Ön kapı (0 kapalı, 1 açık)", "door_0"), @("Orta kapı", "door_2"), @("Hız (km/s)", "Velocity"), @("Kare sayacı", "frames")
)
$vals = @{}
$ep = New-Object System.Net.IPEndPoint([System.Net.IPAddress]::Any, 0)
$keyList = @($keys.GetEnumerator())
$rows = [math]::Max($show.Count, $keyList.Count)

function Put([int]$y, [string]$s, [ConsoleColor]$c = [ConsoleColor]::Gray) {
  # stays inside the window: Windows Terminal does not let the window grow
  $h = [Console]::BufferHeight; $w = [Console]::BufferWidth - 1
  if ($y -ge $h) { return }
  if ($s.Length -gt $w) { $s = $s.Substring(0, $w) }
  [Console]::SetCursorPosition(0, $y)
  Write-Host ($s.PadRight($w)) -ForegroundColor $c -NoNewline
}

# values on the left, keys on the right
function Draw {
  Put 0 "OpenStalk Bridge - OMSI 2 testi   (bu pencere öndeyken tuşlara bas, Q = çıkış)" Cyan
  if ($vals.Count -eq 0) { Put 1 "Eklentiden veri gelmiyor: OMSI 2 açık mı, otobüse bindin mi?" Yellow }
  else { Put 1 "Eklentiden veri geliyor." Green }
  Put 2 ("{0,-46}{1}" -f "  Değerler", "Tuşlar") Cyan
  for ($i = 0; $i -lt $rows; $i++) {
    $a = if ($i -lt $show.Count) { "  {0,-30} {1}" -f $show[$i][0], $vals[$show[$i][1]] } else { "" }
    $b = if ($i -lt $keyList.Count) { "{0}  {1}" -f $keyList[$i].Key, $keyList[$i].Value[0] } else { "" }
    Put (3 + $i) ($a.PadRight(46) + $b)
  }
  Put (4 + $rows) ("Son komut: " + $script:last) DarkGray
}

Clear-Host
$lastDraw = [DateTime]::MinValue
while ($true) {
  try {
    $d = [Text.Encoding]::ASCII.GetString($rx.Receive([ref]$ep))
    foreach ($p in $d.Split(';')) { $kv = $p.Split('='); if ($kv.Count -eq 2) { $vals[$kv[0]] = $kv[1] } }
  } catch { }
  $pressed = $false
  while ([Console]::KeyAvailable) {
    $k = [Console]::ReadKey($true).KeyChar.ToString().ToUpperInvariant()
    if ($k -eq "Q") { $rx.Close(); $tx.Close(); try { [Console]::CursorVisible = $true } catch { }; exit }
    if ($keys.Contains($k)) { & $keys[$k][1]; $pressed = $true }
  }
  if ($pressed -or ((Get-Date) - $lastDraw).TotalMilliseconds -gt 250) { try { Draw } catch { }; $lastDraw = Get-Date }
}
