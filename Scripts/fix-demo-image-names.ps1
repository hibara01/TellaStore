$ErrorActionPreference = "Stop"

$dbSeederPath = "D:\TallaStore\TellaStore\Data\Seed\DbSeeder.cs"
$csvPath = "D:\TallaStore\TellaStore\Data\Seed\demo-product-image-urls.csv"

# اقرأ DbSeeder.cs بترميز UTF8 صريح عشان النصوص العربية تتقرأ صح
$seederText = Get-Content -Path $dbSeederPath -Raw -Encoding UTF8

# استخرج كل نداءات AddMany بالترتيب من الكود نفسه (مصدر الحقيقة الوحيد)
# بدل ما نكتب الأسماء العربية يدويًا هنا (خطر أخطاء إملائية/ترميز)
$pattern = 'AddMany\("([^"]+)",\s*"([^"]+)",\s*(\d+),'
$addManyMatches = [regex]::Matches($seederText, $pattern)

Write-Output ("AddMany calls found in DbSeeder.cs: {0}" -f $addManyMatches.Count)

$newNames = New-Object System.Collections.Generic.List[string]
foreach ($m in $addManyMatches) {
    $prefix = $m.Groups[2].Value
    $count = [int]$m.Groups[3].Value
    for ($i = 1; $i -le $count; $i++) {
        $newNames.Add(("{0} {1:00}" -f $prefix, $i))
    }
}

Write-Output ("Expected product names generated: {0}" -f $newNames.Count)

$lines = Get-Content -Path $csvPath -Encoding UTF8
$header = $lines[0]
$dataLines = $lines[1..($lines.Count - 1)]

Write-Output ("CSV data rows found: {0}" -f $dataLines.Count)

if ($dataLines.Count -ne $newNames.Count) {
    Write-Output "MISMATCH between CSV row count and generated name count. Aborting - no changes written."
    exit 1
}

$outLines = New-Object System.Collections.Generic.List[string]
$outLines.Add($header)
for ($idx = 0; $idx -lt $dataLines.Count; $idx++) {
    $line = $dataLines[$idx]
    $commaIdx = $line.IndexOf(',')
    $rest = $line.Substring($commaIdx)
    $outLines.Add($newNames[$idx] + $rest)
}

# نسخة احتياطية قبل الكتابة فوق الملف الأصلي
Copy-Item -Path $csvPath -Destination "$csvPath.bak" -Force

[System.IO.File]::WriteAllLines($csvPath, [string[]]$outLines, (New-Object System.Text.UTF8Encoding($false)))

Write-Output "WRITE COMPLETE."
Write-Output "---- First 6 lines ----"
Get-Content -Path $csvPath -Encoding UTF8 -TotalCount 6
Write-Output "---- Last 6 lines ----"
Get-Content -Path $csvPath -Encoding UTF8 | Select-Object -Last 6
