function New-LegendReleaseClient {
    Add-Type -AssemblyName System.Net.Http
    $handler = [Net.Http.HttpClientHandler]::new()
    $handler.AllowAutoRedirect = $false
    $client = [Net.Http.HttpClient]::new($handler)
    $client.Timeout = [TimeSpan]::FromSeconds(8)
    $client.MaxResponseContentBufferSize = 1048576
    $client.DefaultRequestHeaders.UserAgent.ParseAdd('Legend-Launcher/1.0')
    $client.DefaultRequestHeaders.Accept.ParseAdd('application/vnd.github+json')
    return $client
}

function Get-LegendReleaseVersion ($Release) {
    if ($null -eq $Release -or $Release.draft -isnot [bool] -or $Release.prerelease -isnot [bool] -or
        $Release.draft -or $Release.prerelease -or $Release.tag_name -cnotmatch '^v(0|[1-9]\d*)\.(0|[1-9]\d*)\.(0|[1-9]\d*)$') {
        throw 'GitHub returned an unsupported release.'
    }
    return [Version]($Release.tag_name.Substring(1))
}
