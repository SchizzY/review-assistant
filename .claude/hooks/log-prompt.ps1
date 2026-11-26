# UserPromptSubmit hook: appends the user's prompt to prompts.md.
# Only records prompts from the session whose ID is passed as the first argument.
param([string]$SessionId)

[Console]::InputEncoding = [System.Text.Encoding]::UTF8
$payload = [Console]::In.ReadToEnd() | ConvertFrom-Json

if ($SessionId -and $payload.session_id -ne $SessionId) { exit 0 }
if (-not $payload.prompt) { exit 0 }

$log = Join-Path $PSScriptRoot '..\..\prompts.md'
$stamp = Get-Date -Format 'yyyy-MM-dd HH:mm:ss'
$entry = "`n## $stamp`n`n$($payload.prompt.Trim())`n"
[System.IO.File]::AppendAllText($log, $entry, (New-Object System.Text.UTF8Encoding $false))
