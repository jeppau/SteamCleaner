# Steam Cleaner 3 (em desenvolvimento)

Primeira etapa: um programa que **só deteta e mostra** os jogos instalados. Não apaga nem altera nada.

- `SteamCleaner.Core`: deteção de Steam, Epic Games, EA, GOG, Ubisoft Connect, Battle.net e Xbox.
- `SteamCleaner.Detector`: a janela. Gera `SteamCleanerDetetor.exe`, um só ficheiro para Windows 10 e 11.
- `../tests`: testes com computadores simulados, sem tocar no disco.

## Compilar e testar

    dotnet build src/SteamCleaner.Detector -c Release
    dotnet run --project tests/SteamCleaner.Core.Tests

Em Linux é preciso o Mono (`mono-devel`), e os testes correm com `mono` em vez de `dotnet run`.

Baseado no [SteamCleaner](https://github.com/Codeusa/SteamCleaner) de Andrew Sampson. Licença GPL-3.0.
