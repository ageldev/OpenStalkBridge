# OpenStalk Bridge - OMSI 2 eklenti testi
# OMSI 2'de bir otobüse bin, sonra bu dosyaya sağ tıkla > "Run with PowerShell".
# Üstte eklentinin gönderdiği değerler görünür, tuşlarla eklentiye komut gönderilir.
$ErrorActionPreference = "Stop"
$rx = New-Object System.Net.Sockets.UdpClient(4447)
$rx.Client.ReceiveTimeout = 150
$tx = New-Object System.Net.Sockets.UdpClient
function Send([string]$s) { $b = [Text.Encoding]::ASCII.GetBytes($s); [void]$tx.Send($b, $b.Length, "127.0.0.1", 4448); $script:last = $s }
function Tap([string]$t) { Send "T:$t"; Start-Sleep -Milliseconds 150; Send "T:${t}_off" }
$keys = [ordered]@{
  "1" = @("Sol sinyal",            { Send "T:blinker_left_set" })
  "2" = @("Sağ sinyal",            { Send "T:blinker_right_set" })
  "3" = @("Sinyal kapat",          { Send "T:blinker_off" })
  "4" = @("Dörtlü",                { Tap "blinker_warn_toggle" })
  "5" = @("Park lambası",          { Send "T:kw_standlicht_toggle" })
  "6" = @("Kısa far",              { Send "T:kw_scheinwerfer_toggle" })
  "7" = @("Uzun far",              { Tap "kw_fernlicht_toggle" })
  "8" = @("Silecek aç/kapa",       { Send "T:kw_wipermode_up" })
  "9" = @("Silecek aralıklı",      { Send "T:cp_wischer_intervall_toggle" })
  "0" = @("Silecek hızlı",         { Send "T:cp_wischer_schnell_toggle" })
  "Y" = @("Silecek suyu",          { Tap "cp_wischer_wascher_button" })
  "H" = @("Korna (yarım saniye)",  { Send "H:horn:1"; Start-Sleep -Milliseconds 500; Send "H:horn:0" })
  "D" = @("Vites D",               { Tap "automatic_D" })
  "N" = @("Vites N",               { Tap "automatic_N" })
  "R" = @("Vites R",               { Tap "automatic_R" })
  "B" = @("El freni aç/kapa",      { Send "T:parking_brake_toggle" })
  "K" = @("Diz çökme düğmesi",     { Send "T:cp_kneeling_toggle" })
  "F" = @("Ön kapı",               { Tap "bus_doorfront0" })
  "A" = @("Arka kapı",             { Send "T:bus_dooraft" })
  "W" = @("Değişken yazma testi: far anahtarı = kısa", { Send "V:cp_schluessel_rot=1" })
}
$show = "lights_sw_blinker","lights_sw_warnblinker","cp_schluessel_rot","lights_sw_fern","cp_wischer_einaus_sw","cp_wischer_intervall_sw",
        "cp_wischer_schnell_sw","cockpit_hupe","cockpit_gangR","cockpit_gangN","cockpit_gang2","bremse_feststell","cp_kneeling_sw",
        "bremse_kneeling","door_0","door_2","Velocity","frames"
$vals = @{}; $script:last = ""; $ep = New-Object System.Net.IPEndPoint([System.Net.IPAddress]::Any, 0); $draw = 0
while ($true) {
  try {
    $d = [Text.Encoding]::ASCII.GetString($rx.Receive([ref]$ep))
    foreach ($p in $d.Split(';')) { $kv = $p.Split('='); if ($kv.Count -eq 2) { $vals[$kv[0]] = $kv[1] } }
  } catch { }
  if ([Console]::KeyAvailable) {
    $k = ([Console]::ReadKey($true).KeyChar.ToString()).ToUpper()
    if ($k -eq "Q") { break }
    if ($keys.Contains($k)) { & $keys[$k][1] }
  }
  if ((Get-Date).Ticks - $draw -gt 3000000) {
    $draw = (Get-Date).Ticks
    Clear-Host
    Write-Host "OpenStalk Bridge - OMSI 2 testi   (Q = çıkış)" -ForegroundColor Cyan
    if ($vals.Count -eq 0) { Write-Host "Eklentiden veri gelmiyor: OMSI 2 açık mı, eklenti yüklendi mi? (OMSI 2\plugins\openstalk_omsi.log)" -ForegroundColor Yellow }
    foreach ($n in $show) { "{0,-26} {1}" -f $n, $vals[$n] }
    Write-Host ""
    foreach ($e in $keys.GetEnumerator()) { "  {0}  {1}" -f $e.Key, $e.Value[0] }
    Write-Host ""; Write-Host "Son komut: $script:last" -ForegroundColor DarkGray
  }
}
$rx.Close(); $tx.Close()
