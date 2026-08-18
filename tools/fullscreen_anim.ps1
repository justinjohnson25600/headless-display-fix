$ErrorActionPreference = 'SilentlyContinue'
Add-Type -AssemblyName System.Windows.Forms, System.Drawing

$bounds = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
$form = New-Object System.Windows.Forms.Form
$form.FormBorderStyle = 'None'
$form.WindowState = 'Maximized'
$form.TopMost = $true
$form.BackColor = 'Black'
$form.ShowInTaskbar = $false
$label = New-Object System.Windows.Forms.Label
$label.Dock = 'Fill'
$label.TextAlign = 'MiddleCenter'
$label.Font = New-Object System.Drawing.Font('Consolas', 120, [System.Drawing.FontStyle]::Bold)
$label.ForeColor = 'White'
$form.Controls.Add($label)

$sw = [System.Diagnostics.Stopwatch]::StartNew()
$timer = New-Object System.Windows.Forms.Timer
$timer.Interval = 15
$global:frameCount = 0
$timer.Add_Tick({
    $script:frameCount++
    # invert colors + move counter every tick: full-screen dirty every ~66Hz
    if ($script:frameCount % 2 -eq 0) {
        $form.BackColor = 'Black'; $label.ForeColor = 'Red'
    } else {
        $form.BackColor = 'Red'; $label.ForeColor = 'Black'
    }
    $label.Text = "{0:D6}" -f $script:frameCount
    if ($sw.ElapsedMilliseconds -gt 14000) { $timer.Stop(); $form.Close() }
})
$timer.Start()
[System.Windows.Forms.Application]::Run($form)
"ran_frames=$($script:frameCount) elapsed_ms=$($sw.ElapsedMilliseconds)" | Out-File "D:\Hermes\diagnostics\crd-1fps\anim_result.txt" -Encoding ascii
