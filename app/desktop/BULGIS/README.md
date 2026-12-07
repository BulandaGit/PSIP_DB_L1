# BULGIS

BULGIS to aplikacja Windows Forms do przeglądania map IOP z bazy PostGIS. Obsługuje siatki H7–H9, wyszukiwanie atrybutów, warstwy punktowe, import SHP, pomiar odległości i eksport PDF.

## Wymagania

- Windows z .NET Framework 4.8 i kompilatorem `csc.exe`.
- Docker Desktop z działającym kontenerem `remote-db-env-test-postgis-1`.
- Dane IOP dla H7, H8 i H9 w tabelach `grid.h3_r7_iop`, `grid.h3_r8_iop` i `grid.h3_r9_iop`.

## Kompilacja i uruchomienie

Uruchom poniższe polecenia w PowerShellu z głównego katalogu repozytorium.

```powershell
$bulgisCompiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$bulgisOutput = New-Item -ItemType Directory -Force -Path '.local/BULGIS'
$bulgisSources = (Get-ChildItem -LiteralPath 'app/desktop/BULGIS' -File -Filter '*.cs').FullName
& $bulgisCompiler /nologo /target:winexe /optimize+ /r:System.Web.Extensions.dll `
    "/out:$($bulgisOutput.FullName)/PSIP GIS.exe" $bulgisSources
if ($LASTEXITCODE -ne 0) { throw 'Kompilacja BULGIS nie powiodła się.' }
& (Join-Path $bulgisOutput.FullName 'PSIP GIS.exe')
```

W oknie BULGIS wybierz **Zaloguj**. Przy pierwszym uruchomieniu aplikacja poprosi o utworzenie lokalnego konta. Po zalogowaniu możesz wybrać poziom siatki i wczytać mapę z Dockera. Jeśli połączenie z PostGIS jest niedostępne, sprawdź stan kontenera poleceniem `docker ps` i ponów wczytanie.

Aplikacja zapisuje warstwy punktowe w pliku `warstwy-punktowe.json` obok pliku EXE. Dane lokalnego konta przechowuje w `%LOCALAPPDATA%/PSIP GIS`.
