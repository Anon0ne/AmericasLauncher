<h1 align="center">☕ <a href="https://buymeacoffee.com/americaslauncher"><b>ME PAGUE UM CAFÉ</b></a></h1>
<p align="center"><b>Você pode me pagar um café para apoiar e desenvolver o Americas Launcher. Lembre-se: o Launcher é gratuito e sempre será!</b></p>

[English](../README.md) | [Türkçe](README.tr.md) | [Русский](README.ru.md) | [中文](README.zh.md) | [Español](README.es.md) | [Italiano](README.it.md) | [Polski](README.pl.md) | **Português (BR)** | [हिन्दी](README.hi.md)

# Americas Launcher

Um launcher moderno para Windows que configura, atualiza, compila e executa automaticamente camadas de compatibilidade do Xbox Series X|S (GDK) no Windows — com acompanhamento ao vivo do progresso do port.

> Este projeto destina-se **apenas a jogos que você possui legalmente**, extraídos no seu próprio PC. O Americas Launcher **não** inclui, baixa ou distribui jogos, chaves ou arquivos SDK de console.

![Americas Launcher - Home](../docs/images/home-view.png)

![Americas Launcher - Launch View](../docs/images/launch-view.png)

## Recursos

- **Interface moderna 720p:** Visual escuro com 8 cartões de runners selecionáveis.
- **Instalação / Atualização em um clique:** Verifica e instala dependências via `winget` (Git, Visual Studio C++ Build Tools, Rust), clona e compila localmente cada runner.
- **Console integrado:** A saída do runner e os logs de compilação de shaders/pipelines aparecem diretamente no launcher.
- **Stop Game:** O botão de iniciar vira **Stop Game** para encerrar o jogo ou a compilação a qualquer momento.
- **Configurações por runner:** Opções individuais de **Pipeline**, **Xbox Series X/S** e **Resolução** (`540p`, `720p`, `1080p`, `2K`, `4K`).
- **Status do port ao vivo:** Acompanhamento em tempo real pelo [Portwatch VI](https://portwatch-vi.xyz/).
- **Custom Runners:** em **Settings > Custom Runners** você pode adicionar até três runners próprios (Custom Runner 1, 2 e 3): cole a URL de um repositório do GitHub (sem `.git`) e o launcher o clona, compila e inicia como qualquer outro runner. O repositório precisa compilar como um fork do VIctory (`cargo build --release`, `target\release\victory.exe`). Você pode renomeá-los na página Launch com o lápis do cartão.
- **Home:** o launcher abre na Home, com **Quick Play** (configure um runner uma vez e depois Check Update, Build e Play), as Release Notes e uma lista de Planned / Future Updates.
- **Página Nvidia - VIctory:** página própria dentro de Launch: Install / Check for updates, Play with Framegen, configurações de DLSS, mouse e teclado e um log próprio.
- **Save e Mods (somente Nvidia - VIctory):** mostram a pasta de saves do jogo e a pasta de mods (`%LOCALAPPDATA%\victory\mods`) e permitem abri-las.
- **Auto Update:** se ativado em Settings, as novas versões do launcher são instaladas ao iniciar, sem clicar em nada.

## Runners suportados

| Runner | Baseado em | Melhor com | Repositório |
|---|---|---|---|
| **XCL** | Camada de compatibilidade Xbox Series independente | Both | [xcl-dev/xcl](https://github.com/xcl-dev/xcl) |
| **Dexnom - VIctory Based** | Fork do VIctory | Both | [DexNom/VIctory](https://github.com/DexNom/VIctory) |
| **KLBF-LAB** | Fork do VIctory | AMD | [PastiiJay/klbf-lab](https://github.com/PastiiJay/klbf-lab) |
| **VIctory(Original)** | Camada de compatibilidade VIctory original | Unknown | [Marvisak/VIctory](https://github.com/Marvisak/VIctory) |
| **hyphenn - VIctory Based** | Fork do VIctory | Unknown | [fxceless/victory-fork](https://github.com/fxceless/victory-fork) |
| **Nvidia - VIctory Based** | Fork do VIctory (baseado no AvatarManz) | Nvidia | [trustno1-coder/VIctory-NVIDIA](https://github.com/trustno1-coder/VIctory-NVIDIA) |
| **CGBJ - Victory Based** | Fork do VIctory | Nvidia | [DoubleGhosty/cool_fox](https://github.com/DoubleGhosty/cool_fox) |
| **Custom Runner 1 / 2 / 3** | Seu próprio repositório (compila como um fork do VIctory) | Unknown | A URL que você informa em Settings > Custom Runners |

_Custom Runners são projetos de terceiros que você mesmo adiciona; revise o código antes de executá-los._

## Como usar

1. Abra **Settings** e selecione **Game Folder** e **Game Executable** (`Game.exe`).
2. Vá para **Launch** e clique no runner desejado.
3. Clique em **Install / Update** para instalar as dependências e compilar.
4. Clique em **Launch Game**.

## Licença

[GNU GPL v2](../LICENSE) (`GPL-2.0-only`).
