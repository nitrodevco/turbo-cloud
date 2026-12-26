# Tries install.sh on this computer: in an empty Ubuntu of its own in Docker, with this folder as it
# is now, committed or not, and the same for the panel and the site inside it and for a nitro-next
# beside it, when they are checked out (scripts/linux/README.md). What isn't comes from GitHub, where a
# real install takes all of it from.
#
#   try.ps1           make the Ubuntu and install in it; again, it asks everything again in the same one
#   try.ps1 -Push     give it this folder as it is now, as a push to GitHub would
#   try.ps1 -Remove   take away everything this made
param(
    [switch]$Push,
    [switch]$Remove
)

$ErrorActionPreference = 'Stop'

$name = 'turbo-try'
$root = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
$repos = Join-Path ([IO.Path]::GetTempPath()) $name
$parts = [ordered]@{ server = $root; panel = "$root/turbo-admin"; site = "$root/turbo-web" }
# In this folder's own or any above it.
for ($above = Split-Path $root; $above -and -not $parts['client']; $above = Split-Path $above) {
    if (Test-Path (Join-Path $above 'nitro-next/.git')) { $parts['client'] = Join-Path $above 'nitro-next' }
}
foreach ($part in @($parts.Keys)) { if (-not (Test-Path (Join-Path $parts[$part] '.git'))) { $parts.Remove($part) } }
# What each is called in the Ubuntu, as on GitHub.
$projects = @{ server = 'turbo-cloud'; panel = 'turbo-admin'; site = 'turbo-web'; client = 'nitro-next' }

# What the installer proposes here, as if it had been answered before: addresses that work in a
# browser on this computer, without a domain or a certificate.
$answers = @'
DOMAIN=hotel.localhost
SITE_URL=http://hotel.localhost:8080
PANEL_URL=http://admin.hotel.localhost:8080
CLIENT_URL=http://play.hotel.localhost:8080
GAMEDATA_URL=http://hotel.localhost:8080/gamedata
GAME_URL=ws://hotel.localhost:8080/ws
IMAGER_URL=http://imager.hotel.localhost:8080
ASSETS_URL=http://assets.hotel.localhost:8080
'@
$hosts = 'hotel', 'admin.hotel', 'play.hotel', 'imager.hotel', 'assets.hotel'

# Ubuntu with systemd, which the installer needs.
$dockerfile = @'
FROM ubuntu:24.04
RUN apt-get update -qq && DEBIAN_FRONTEND=noninteractive apt-get install -y -qq systemd systemd-sysv dbus sudo iproute2 curl ca-certificates >/dev/null && apt-get clean
RUN systemctl mask systemd-udevd.service getty.target console-getty.service systemd-logind.service
RUN printf '[safe]\n\tdirectory = *\n' >/etc/gitconfig
STOPSIGNAL SIGRTMIN+3
CMD ["/sbin/init"]
'@

function Invoke-Checked([string]$what, [scriptblock]$command) {
    & $command
    if ($LASTEXITCODE -ne 0) { throw "$what failed." }
}

# In a repository of its own, so nothing here is staged or committed. Says whether anything is new.
function Save-Snapshot([string]$repo, [string]$root) {
    $git = '--git-dir', $repo, '--work-tree', $root, '-c', 'core.safecrlf=false', '-c', 'advice.addEmbeddedRepo=false'

    if (-not (Test-Path $repo)) {
        try {
            Invoke-Checked 'Making the copy' { git init --quiet --bare --initial-branch main $repo }
            Invoke-Checked 'Making the copy' { git --git-dir $repo fetch --quiet --depth 1 $root HEAD:refs/heads/main }
            Invoke-Checked 'Making the copy' { git @git read-tree main }
        }
        catch {
            # Half a copy would be taken for a whole one the next time.
            if (Test-Path $repo) { Remove-Item -Recurse -Force $repo }
            throw
        }
    }

    Push-Location $root
    try {
        # What this checkout alone leaves out, beside .gitignore.
        $exclude = git rev-parse --git-path info/exclude
        if (Test-Path $exclude) { Copy-Item $exclude (Join-Path $repo 'info/exclude') }

        Invoke-Checked 'Copying this folder' { git @git add --all }
        git @git diff --cached --quiet
        if ($LASTEXITCODE -eq 0) { return $false }
        Invoke-Checked 'Copying this folder' { git @git -c user.name=try -c user.email=try@localhost commit --quiet --no-verify -m 'This folder as it is' }
        return $true
    }
    finally { Pop-Location }
}

docker version --format ' ' | Out-Null
if ($LASTEXITCODE -ne 0) { throw 'Docker is not running. Start Docker Desktop first.' }
$made = [bool](docker ps --all --quiet --filter "name=^$name$")

if ($Remove) {
    if ($made) { docker rm --force --volumes $name | Out-Null }
    if (docker images --quiet $name) { docker rmi $name | Out-Null }
    if (Test-Path $repos) { Remove-Item -Recurse -Force $repos }
    Write-Host 'Removed.'
    return
}

New-Item -ItemType Directory -Force $repos | Out-Null
$new = @($parts.Keys | Where-Object { Save-Snapshot (Join-Path $repos "$($projects[$_]).git") $parts[$_] })

if ($Push) {
    if (-not $made) { throw 'There is nothing to give it to yet. Run try.ps1 first.' }
    # The imager is in the client's.
    if ($new -contains 'client') { $new += 'imager' }
    if ($new) { Write-Host "Given. The hotel deploys it within five minutes, or now with: turbo deploy $new" }
    else { Write-Host 'Nothing changed since the last time.' }
    return
}

if ($made) {
    docker start $name | Out-Null
}
else {
    Write-Host 'Making an empty Ubuntu...'
    Invoke-Checked 'Building it' { $dockerfile | docker build --quiet --tag $name - | Out-Null }

    $options = $hosts | ForEach-Object { '--add-host', "$_.localhost:127.0.0.1" }
    docker run --detach --name $name --privileged --cgroupns=private --tmpfs /run --tmpfs /run/lock `
        --publish 127.0.0.1:8080:8080 @options `
        --mount "type=bind,source=$repos,target=/repos,readonly" $name | Out-Null
    if ($LASTEXITCODE -ne 0) {
        docker rm --force $name | Out-Null
        throw 'It could not start. If port 8080 is in use, close what has it first.'
    }
    Start-Sleep -Seconds 3
}
# Not over what was answered there; `turbo remove` takes them away.
$answers.Replace("`r", '') | docker exec --interactive $name bash -c '[ -e /etc/turbo/answers ] || { mkdir -p /etc/turbo && tr -d ''\r'' >/etc/turbo/answers; }'

Write-Host @"

Press Enter for the addresses it proposes: they work in a browser on this computer.
A terminal inside it: docker exec -it $name bash

"@

docker cp --quiet (Join-Path $PSScriptRoot 'install.sh') "${name}:/root/install.sh"
$from = ($parts.Keys | ForEach-Object { "--repo $_=/repos/$($projects[$_]).git" }) -join ' '
# Through a pipe, as curl gives it to bash.
docker exec --interactive --tty $name bash -c "cat /root/install.sh | bash -s -- $from"
