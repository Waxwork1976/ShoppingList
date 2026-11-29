# Shared helpers for setup.ps1, deploy.ps1 and destroy.ps1. Requires PowerShell 7+ and the Azure CLI.
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true

$RepoRoot = Split-Path -Parent $PSScriptRoot
$ApiScope = 'Lists.ReadWrite'

function Write-Step([string]$Message) { Write-Host "`n==> $Message" -ForegroundColor Cyan }

function Invoke-Az {
    # Runs az and returns parsed JSON (or $null for empty output).
    $out = & az @args --only-show-errors -o json
    if ($LASTEXITCODE -ne 0) { throw "az $($args -join ' ') failed." }
    if ([string]::IsNullOrWhiteSpace(($out -join ''))) { return $null }
    return ($out -join "`n") | ConvertFrom-Json
}

function Invoke-WithRetry([scriptblock]$Action, [int]$Attempts = 8, [int]$DelaySeconds = 15, [string]$What = 'operation') {
    for ($i = 1; $i -le $Attempts; $i++) {
        try { return & $Action }
        catch {
            if ($i -eq $Attempts) { throw }
            Write-Host "   $What failed ($($_.Exception.Message.Split("`n")[0])). Retrying in $DelaySeconds s ($i/$Attempts)..." -ForegroundColor Yellow
            Start-Sleep -Seconds $DelaySeconds
        }
    }
}

function Assert-AzLogin {
    if (-not (Get-Command az -ErrorAction SilentlyContinue)) { throw 'Install the Azure CLI first: https://aka.ms/installazurecli' }
    # Not being signed in is expected here: let az fail without stopping the script.
    $PSNativeCommandUseErrorActionPreference = $false
    $account = & az account show -o json 2>$null
    $signedIn = $LASTEXITCODE -eq 0
    $PSNativeCommandUseErrorActionPreference = $true
    if (-not $signedIn) {
        Write-Step 'Signing in to Azure'
        & az login --only-show-errors | Out-Null
        $account = & az account show -o json
    }
    $account = ($account -join "`n") | ConvertFrom-Json
    Write-Host "   Subscription: $($account.name) ($($account.id))"
    return $account
}

function Get-SignedInPrincipal {
    $account = Invoke-Az account show
    if ($account.user.type -eq 'servicePrincipal') {
        $sp = Invoke-Az ad sp show --id $account.user.name
        return @{ Id = $sp.id; Type = 'ServicePrincipal' }
    }
    $me = Invoke-Az ad signed-in-user show
    return @{ Id = $me.id; Type = 'User' }
}

# Returns the service principal of an app, creating it if missing. A list query is used because
# 'az ad sp show' fails when it does not exist, which stops the script ($PSNativeCommandUseErrorActionPreference).
function Get-OrCreateServicePrincipal([string]$AppId) {
    $sp = Invoke-Az ad sp list --filter "appId eq '$AppId'" --query '[0]'
    if (-not $sp) { $sp = Invoke-Az ad sp create --id $AppId }
    return $sp
}

function Invoke-Graph([string]$Method, [string]$Uri, $Body) {
    $file = New-TemporaryFile
    try {
        $Body | ConvertTo-Json -Depth 10 | Set-Content -Path $file -Encoding utf8NoBOM
        & az rest --method $Method --uri $Uri --headers 'Content-Type=application/json' --body "@$file" --only-show-errors | Out-Null
        if ($LASTEXITCODE -ne 0) { throw "Graph $Method $Uri failed." }
    }
    finally { Remove-Item $file -ErrorAction SilentlyContinue }
}

# Creates (or updates) the Entra ID app registration used by the website to sign in and by the API to validate tokens.
# Personal and work Microsoft accounts can sign in; the API then only lets in the household's emails.
function Initialize-AppRegistration([string]$DisplayName, [string[]]$RedirectUris) {
    Write-Step "App registration '$DisplayName'"
    $app = Invoke-Az ad app list --display-name $DisplayName --query '[0]'
    if (-not $app) {
        $app = Invoke-Az ad app create --display-name $DisplayName --sign-in-audience AzureADMyOrg
        Write-Host "   Created app $($app.appId)"
    }
    else { Write-Host "   Found app $($app.appId)" }

    $uri = "https://graph.microsoft.com/v1.0/applications/$($app.id)"
    $current = Invoke-Az rest --method GET --uri $uri
    $scope = $current.api.oauth2PermissionScopes | Where-Object { $_.value -eq $ApiScope } | Select-Object -First 1
    $scopeId = if ($scope) { $scope.id } else { [guid]::NewGuid().ToString() }

    # 1) v2 tokens + the delegated scope (must come before allowing personal accounts)
    Invoke-Graph PATCH $uri @{
        identifierUris = @("api://$($app.appId)")
        api            = @{
            requestedAccessTokenVersion = 2
            oauth2PermissionScopes      = @(@{
                    id                      = $scopeId
                    value                   = $ApiScope
                    type                    = 'User'
                    isEnabled               = $true
                    adminConsentDisplayName = 'Read and edit shopping lists'
                    adminConsentDescription = 'Allows the Panier app to read and edit your shopping lists.'
                    userConsentDisplayName  = 'Lire et modifier vos listes de courses'
                    userConsentDescription  = 'Permet à Panier de lire et modifier vos listes de courses.'
                })
        }
    }
    # 2) personal + work accounts, SPA redirect URIs, no implicit flow (auth code + PKCE)
    $existing = @($current.spa.redirectUris)
    $uris = @($existing + $RedirectUris | Where-Object { $_ } | Sort-Object -Unique)
    Invoke-Graph PATCH $uri @{
        signInAudience = 'AzureADandPersonalMicrosoftAccount'
        spa            = @{ redirectUris = $uris }
        web            = @{ implicitGrantSettings = @{ enableAccessTokenIssuance = $false; enableIdTokenIssuance = $false } }
    }
    $null = Get-OrCreateServicePrincipal $app.appId
    return $app.appId
}

function Deploy-Infrastructure {
    param(
        [Parameter(Mandatory)] [string]$ResourceGroup,
        [Parameter(Mandatory)] [string]$Location,
        [Parameter(Mandatory)] [string]$AuthClientId,
        [Parameter(Mandatory)] [string]$AllowedUsers,
        [string]$NamePrefix = 'panier',
        [string]$AiLocation = 'swedencentral',
        [string]$AllowedTenants = '',
        [bool]$CosmosFreeTier = $true,
        [string]$AiModelName = 'gpt-5-nano',
        [string]$AiModelVersion = '2025-08-07',
        [string]$AiDeploymentSku = 'GlobalStandard',
        [string]$DeployerPrincipalId = ''
    )
    Write-Step "Resource group $ResourceGroup ($Location)"
    Invoke-Az group create --name $ResourceGroup --location $Location --tags app=shoppinglist | Out-Null

    # The deployer gets blob data access to upload the website. A pipeline passes its own object id
    # (service principals usually cannot read the directory to look it up).
    $principal = if ($DeployerPrincipalId) { @{ Id = $DeployerPrincipalId; Type = 'ServicePrincipal' } } else { Get-SignedInPrincipal }
    Write-Step 'Deploying Azure resources (Bicep) — this takes a few minutes the first time'
    $name = "shoppinglist-$(Get-Date -Format 'yyyyMMddHHmmss')"
    $result = Invoke-Az deployment group create `
        --resource-group $ResourceGroup --name $name `
        --template-file (Join-Path $PSScriptRoot 'main.bicep') `
        --parameters namePrefix=$NamePrefix location=$Location aiLocation=$AiLocation `
        authClientId=$AuthClientId allowedUsers=$AllowedUsers allowedTenants=$AllowedTenants `
        cosmosFreeTier=$($CosmosFreeTier.ToString().ToLower()) `
        aiModelName=$AiModelName aiModelVersion=$AiModelVersion aiDeploymentSku=$AiDeploymentSku `
        deployerPrincipalId=$($principal.Id) deployerPrincipalType=$($principal.Type)
    $o = $result.properties.outputs
    $outputs = [ordered]@{
        StorageAccount = $o.storageAccountName.value
        WebUrl         = $o.webUrl.value
        FunctionApp    = $o.functionAppName.value
        ApiBaseUrl     = $o.apiBaseUrl.value
        AiEndpoint     = $o.aiEndpoint.value
    }

    Write-Step 'Enabling the static website'
    $key = (Invoke-Az storage account keys list --account-name $outputs.StorageAccount --resource-group $ResourceGroup)[0].value
    Invoke-Az storage blob service-properties update --account-name $outputs.StorageAccount --account-key $key `
        --static-website --index-document index.html --404-document 200.html | Out-Null
    return $outputs
}

function Get-Outputs([string]$ResourceGroup) {
    $d = Invoke-Az deployment group list --resource-group $ResourceGroup --query "[?starts_with(name, 'shoppinglist-') && properties.provisioningState=='Succeeded'] | sort_by(@, &properties.timestamp) | [-1]"
    if (-not $d) { throw "No successful deployment found in $ResourceGroup. Run setup.ps1 first." }
    $o = $d.properties.outputs
    return [ordered]@{
        StorageAccount = $o.storageAccountName.value
        WebUrl         = $o.webUrl.value
        FunctionApp    = $o.functionAppName.value
        ApiBaseUrl     = $o.apiBaseUrl.value
        AiEndpoint     = $o.aiEndpoint.value
    }
}

function Publish-Api([string]$ResourceGroup, [string]$FunctionApp) {
    Write-Step "Publishing the API to $FunctionApp"
    $project = Join-Path $RepoRoot 'api/ShoppingList.Api/ShoppingList.Api.csproj'
    $out = Join-Path $RepoRoot 'api/publish'
    $zip = Join-Path $RepoRoot 'api/api.zip'
    Remove-Item $out, $zip -Recurse -Force -ErrorAction SilentlyContinue
    & dotnet publish $project -c Release -o $out --nologo
    if ($LASTEXITCODE -ne 0) { throw 'dotnet publish failed.' }
    Compress-Archive -Path (Join-Path $out '*') -DestinationPath $zip -Force
    Invoke-WithRetry -What 'Zip deployment' {
        Invoke-Az functionapp deployment source config-zip --resource-group $ResourceGroup --name $FunctionApp --src $zip | Out-Null
    }
}

function Publish-Web([hashtable]$Outputs, [string]$AuthClientId) {
    Write-Step "Building and uploading the website to $($Outputs.WebUrl)"
    $web = Join-Path $RepoRoot 'web'
    Push-Location $web
    try {
        & npm ci --no-audit --no-fund
        if ($LASTEXITCODE -ne 0) { throw 'npm ci failed.' }
        # Always build from scratch: generating over a previous .output can leave a duplicated
        # tail in index.html, which then shows the app's settings as text on every page.
        Remove-Item (Join-Path $web '.output') -Recurse -Force -ErrorAction SilentlyContinue
        & npm run generate
        if ($LASTEXITCODE -ne 0) { throw 'nuxt generate failed.' }
    }
    finally { Pop-Location }

    $public = Join-Path $web '.output/public'
    # Never upload a broken app shell.
    foreach ($f in @('index.html', '200.html')) {
        $html = Get-Content -Raw (Join-Path $public $f)
        if (([regex]::Matches($html, '</html>')).Count -ne 1) { throw "$f is malformed (several </html>). Not uploading." }
    }
    @{
        apiBaseUrl  = $Outputs.ApiBaseUrl
        clientId    = $AuthClientId
        authority   = 'https://login.microsoftonline.com/common'
        scopes      = @("api://$AuthClientId/$ApiScope")
        redirectUri = "$($Outputs.WebUrl)/"
    } | ConvertTo-Json | Set-Content -Path (Join-Path $public 'config.json') -Encoding utf8NoBOM

    Invoke-WithRetry -What 'Upload (waiting for storage permissions to propagate)' {
        Invoke-Az storage blob upload-batch --account-name $Outputs.StorageAccount --auth-mode login `
            --destination '$web' --source $public --overwrite | Out-Null
    }
    # The app shell must never be cached, so a new deploy is picked up at once.
    foreach ($f in @('index.html', '200.html', '404.html', 'config.json')) {
        if (Test-Path (Join-Path $public $f)) {
            Invoke-Az storage blob update --account-name $Outputs.StorageAccount --auth-mode login `
                --container-name '$web' --name $f --content-cache-control 'no-cache' | Out-Null
        }
    }
}
