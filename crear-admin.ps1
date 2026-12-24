$ErrorActionPreference = "Stop"

$mysql = "C:\Program Files\MySQL\MySQL Server 8.4\bin\mysql.exe"
$hashTool = ".\tools\AdminHash\bin\Debug\net8.0\AdminHash.dll"
$email = "admin.audit@marketplace.test"
$name = "Administrador Marketplace"
$api = "http://localhost:5000"

$securePassword = $null
$bstr = [IntPtr]::Zero
$plainPassword = $null
$hash = $null

try {
    Write-Host "`n=== CREAR ADMINISTRADOR DE PRUEBAS ===" -ForegroundColor Cyan

    if (!(Test-Path $mysql)) {
        throw "No se encuentra mysql.exe."
    }

    if (!(Test-Path $hashTool)) {
        throw "No se encuentra la utilidad BCrypt .NET 8."
    }

    $securePassword = Read-Host "Contraseña del administrador (mínimo 12 caracteres)" -AsSecureString

    if ($securePassword.Length -lt 12) {
        throw "La contraseña debe tener al menos 12 caracteres."
    }

    $bstr = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($securePassword)
    $plainPassword = [Runtime.InteropServices.Marshal]::PtrToStringBSTR($bstr)

    Write-Host "`n=== GENERAR HASH BCRYPT ===" -ForegroundColor Cyan

    $env:MARKETPLACE_ADMIN_PASSWORD = $plainPassword
    $hashOutput = & dotnet $hashTool
    $hashExitCode = $LASTEXITCODE
    Remove-Item Env:\MARKETPLACE_ADMIN_PASSWORD -ErrorAction SilentlyContinue

    if ($hashExitCode -ne 0) {
        throw "Falló la generación del hash BCrypt."
    }

    $hash = ($hashOutput | Out-String).Trim()

    if ($hash -notmatch '^\$2[aby]\$') {
        throw "El resultado no parece un hash BCrypt válido."
    }

    Write-Host "Hash BCrypt generado correctamente." -ForegroundColor Green

    $sql = @"
SELECT CONCAT(DATABASE(), '|', CURRENT_USER());

INSERT INTO users
(name, email, password_hash, role, auth_provider, promotions_authorized, terms_accepted)
SELECT
'$name',
'$email',
'$hash',
'ADMIN',
'LOCAL',
0,
1
WHERE DATABASE() = 'marketplace_test'
AND CURRENT_USER() = 'marketplace_test_runner@127.0.0.1'
AND NOT EXISTS (
    SELECT 1 FROM users WHERE email = '$email'
);

SELECT CONCAT('INSERTED=', ROW_COUNT());

SELECT CONCAT('ADMIN=', id, '|', role, '|', email)
FROM users
WHERE email = '$email';
"@

    Write-Host "`nSe solicitará la contraseña MySQL." -ForegroundColor Yellow

    $result = & $mysql --batch --skip-column-names `
        --protocol=TCP -h 127.0.0.1 `
        -u marketplace_test_runner -p marketplace_test -e $sql

    if ($LASTEXITCODE -ne 0) {
        throw "MySQL rechazó la operación."
    }

    $result | ForEach-Object { Write-Host $_ }

    $identity = $result | Where-Object {
        "$_" -eq "marketplace_test|marketplace_test_runner@127.0.0.1"
    }

    if (!$identity) {
        throw "La identidad de la base de datos no coincide. Operación detenida."
    }

    $inserted = $result | Where-Object { "$_" -eq "INSERTED=1" }
    $adminLine = $result | Where-Object { "$_" -like "ADMIN=*" }

    if (!$inserted) {
        throw "No se creó una cuenta nueva. El correo podría existir ya. No se intentará iniciar sesión."
    }

    if (!$adminLine -or "$adminLine" -notmatch '\|ADMIN\|') {
        throw "No se pudo verificar el administrador creado."
    }

    Write-Host "`nAdministrador creado correctamente." -ForegroundColor Green

    Write-Host "`n=== VERIFICAR LOGIN EN LA API ===" -ForegroundColor Cyan

    $loginBody = @{
        Email = $email
        Password = $plainPassword
    } | ConvertTo-Json

    $login = Invoke-RestMethod `
        -Uri "$api/api/Auth/login" `
        -Method POST `
        -ContentType "application/json" `
        -Body $loginBody

    if ($login.token -and $login.user.role -eq "ADMIN") {
        Write-Host "LOGIN CORRECTO" -ForegroundColor Green
        Write-Host "Correo: $($login.user.email)"
        Write-Host "Rol: $($login.user.role)"
        Write-Host "Token recibido: SI (no se muestra)"
    }
    else {
        throw "La API no confirmó el rol ADMIN."
    }
}
catch {
    Write-Host "`nERROR: $($_.Exception.Message)" -ForegroundColor Red
}
finally {
    Remove-Item Env:\MARKETPLACE_ADMIN_PASSWORD -ErrorAction SilentlyContinue

    if ($bstr -ne [IntPtr]::Zero) {
        [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($bstr)
    }

    $plainPassword = $null
    $hash = $null
    $securePassword = $null
    $loginBody = $null
}
