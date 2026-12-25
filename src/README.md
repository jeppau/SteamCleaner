# Steam Cleaner 3 (em desenvolvimento)

Mostra os jogos instalados e o que pode ser limpo. Só limpa o que a pessoa escolher e confirmar, e só para a Reciclagem.

- `SteamCleaner.Core`: deteção de Steam, Epic Games, EA, GOG, Ubisoft Connect, Battle.net e Xbox, e regras de limpeza (`Cleanup`).
- `SteamCleaner.Detector`: a janela. Gera `SteamCleaner.exe`, um só ficheiro para Windows 10 e 11.
- `../tests`: testes com computadores simulados, sem tocar no disco.

## Regras de limpeza

- Um ficheiro só é marcado se o nome completo for o de um instalador público conhecido **e** estiver numa pasta de instaladores dentro do jogo. O nome do jogo nunca conta.
- A pasta partilhada da Steam (`Steamworks Shared`) nunca é marcada.
- Jogos nunca abertos, instaladores da EA, downloads e restos ficam "para rever".
- Se alguma parte da Steam não puder ser lida, não se procuram restos de jogos desinstalados.
- Atalhos para outras pastas (junctions e symlinks) nunca são seguidos.
- Restos que parecem ter saves ou mods ficam à parte e só são escolhidos se a pessoa carregar neles.
- Antes de mover, a procura é repetida. O que mudou entretanto fica como estava.

## Compilar e testar

    dotnet build src/SteamCleaner.Detector -c Release
    dotnet run --project tests/SteamCleaner.Core.Tests

Em Linux é preciso o Mono (`mono-devel`), e os testes correm com `mono` em vez de `dotnet run`.

Baseado no [SteamCleaner](https://github.com/Codeusa/SteamCleaner) de Andrew Sampson. Licença GPL-3.0.
