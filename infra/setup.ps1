<#
.SYNOPSIS
  Creates every Azure resource for the shopping list app and deploys it. Safe to run again.

.EXAMPLE
  ./infra/setup.ps1 -ResourceGroup rg-panier -Location switzerlandnorth -AllowedUsers "colin@outlook.com,partner@outlook.com"

.EXAMPLE
  # Also prepare GitHub Actions deployment (OIDC, no secrets stored in GitHub)
  ./infra/setup.ps1 -ResourceGroup rg-panier -Location switzerlandnorth -AllowedUsers "colin@outlook.com" -GitHubRepo Waxwork1976/ShoppingList
#>
#Requires -Version 7.0
[CmdletBinding()]
param(
    [Parameter(Mandatory)] [string]$ResourceGroup,
    [string]$Location = 'switzerlandnorth',
    [Parameter(Mandatory)] [string]$AllowedUsers,
    [string]$NamePrefix = 'panier',
    [string]$AiLocation = 'swedencentral',
    [string]$AllowedTenants = '',
    [string]$AppName = 'Panier',
    [bool]$CosmosFreeTier = $true,
    [string]$AiModelName = 'gpt-5-nano',
    [string]$AiModelVersion = '2025-08-07',
    [string]$AiDeploymentSku = 'GlobalStandard',
    [string]$GitHubRepo = '',
    [switch]$SkipCode
)
. (Join-Path $PSScriptRoot 'lib.ps1')

$account = Assert-AzLogin

# 1. App registration (redirect URIs are completed once the website address is known)
$clientId = Initialize-AppRegistration -DisplayName $AppName -RedirectUris @('http://localhost:3000/')

# 2. Azure resources
$outputs = Deploy-Infrastructure -ResourceGroup $ResourceGroup -Location $Location -AuthClientId $clientId `
    -AllowedUsers $AllowedUsers -NamePrefix $NamePrefix -AiLocation $AiLocation -AllowedTenants $AllowedTenants `
    -CosmosFreeTier $CosmosFreeTier -AiModelName $AiModelName -AiModelVersion $AiModelVersion -AiDeploymentSku $AiDeploymentSku

# 3. Website address as sign-in redirect
Initialize-AppRegistration -DisplayName $AppName -RedirectUris @('http://localhost:3000/', "$($outputs.WebUrl)/") | Out-Null

# 4. GitHub Actions (optional)
if ($GitHubRepo) {
    Write-Step "GitHub Actions deployment for $GitHubRepo"
    $ghName = "$AppName-github-deploy"
    $gh = Invoke-Az ad app list --display-name $ghName --query '[0]'
    if (-not $gh) { $gh = Invoke-Az ad app create --display-name $ghName }
    $ghSp = & az ad sp show --id $gh.appId -o json 2>$null
    if ($LASTEXITCODE -ne 0) { $ghSp = Invoke-Az ad sp create --id $gh.appId } else { $ghSp = ($ghSp -join "`n") | ConvertFrom-Json }

    $existing = Invoke-Az ad app federated-credential list --id $gh.id
    if (-not ($existing | Where-Object { $_.name -eq 'main-branch' })) {
        $fc = New-TemporaryFile
        @{
            name      = 'main-branch'
            issuer    = 'https://token.actions.githubusercontent.com'
            subject   = "repo:$($GitHubRepo):ref:refs/heads/main"
            audiences = @('api://AzureADTokenExchange')
        } | ConvertTo-Json | Set-Content $fc -Encoding utf8NoBOM
        Invoke-Az ad app federated-credential create --id $gh.id --parameters "@$fc" | Out-Null
        Remove-Item $fc
    }
    $rgId = (Invoke-Az group show --name $ResourceGroup).id
    foreach ($role in @('Contributor', 'Role Based Access Control Administrator')) {
        Invoke-WithRetry -What "Role '$role'" {
            Invoke-Az role assignment create --assignee-object-id $ghSp.id --assignee-principal-type ServicePrincipal --role $role --scope $rgId | Out-Null
        }
    }

    $vars = [ordered]@{
        AZURE_CLIENT_ID       = $gh.appId
        AZURE_PRINCIPAL_ID    = $ghSp.id
        AZURE_TENANT_ID       = $account.tenantId
        AZURE_SUBSCRIPTION_ID = $account.id
        AZURE_RESOURCE_GROUP  = $ResourceGroup
        AZURE_LOCATION        = $Location
        AZURE_AI_LOCATION     = $AiLocation
        NAME_PREFIX           = $NamePrefix
        AUTH_CLIENT_ID        = $clientId
        ALLOWED_USERS         = $AllowedUsers
        ALLOWED_TENANTS       = $AllowedTenants
        COSMOS_FREE_TIER      = $CosmosFreeTier.ToString().ToLower()
        AI_MODEL_NAME         = $AiModelName
        AI_MODEL_VERSION      = $AiModelVersion
        AI_DEPLOYMENT_SKU     = $AiDeploymentSku
    }
    if (Get-Command gh -ErrorAction SilentlyContinue) {
        foreach ($k in $vars.Keys) {
            if ($vars[$k]) { & gh variable set $k --repo $GitHubRepo --body $vars[$k] }
        }
        Write-Host '   GitHub repository variables set.'
    }
    else {
        Write-Host '   GitHub CLI not found. Add these repository variables (Settings > Secrets and variables > Actions > Variables):' -ForegroundColor Yellow
        $vars.GetEnumerator() | ForEach-Object { Write-Host "   $($_.Key) = $($_.Value)" }
    }
}

# 5. Code
if (-not $SkipCode) {
    Publish-Api -ResourceGroup $ResourceGroup -FunctionApp $outputs.FunctionApp
    Publish-Web -Outputs $outputs -AuthClientId $clientId
}

Write-Step 'Done'
Write-Host "   Website : $($outputs.WebUrl)"
Write-Host "   API     : $($outputs.ApiBaseUrl)"
Write-Host "   Sign-in : app registration $clientId"
