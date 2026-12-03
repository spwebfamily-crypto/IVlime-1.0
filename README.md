<div align="center">

![IVlime 1.0 — experimental graphics research](docs/ivlime-banner.gif)

### Compatibilidade Xbox Series no Windows · Experimental Windows compatibility

**Windows x64** &nbsp; • &nbsp; **DirectX 12 / Vulkan** &nbsp; • &nbsp; **Pesquisa de shaders** &nbsp; • &nbsp; **RTX 4060**

[🇧🇷 Português](#português) &nbsp; | &nbsp; [🇺🇸 English](#english) &nbsp; | &nbsp; [📥 Downloads](#downloads) &nbsp; | &nbsp; [📊 Medições / Measurements](#medições-e-limitações) &nbsp; | &nbsp; [📖 Validação / Validation](docs/rtx4060-validation.md) &nbsp; | &nbsp; [🤝 Créditos / Credits](#créditos--credits)

</div>

**Projeto independente de [@spwebfamily-crypto](https://github.com/spwebfamily-crypto).** O IVlime usa bases de código aberto creditadas abaixo. A continuação do projeto está em [IVlime 2](https://github.com/spwebfamily-crypto/IVlime-2).

**Independent project by [@spwebfamily-crypto](https://github.com/spwebfamily-crypto).** IVlime builds on the open-source projects credited below. Development continues in [IVlime 2](https://github.com/spwebfamily-crypto/IVlime-2).

Na RTX 4060 desktop, o launcher oferece perfis DirectX 12 em **1080p Equilibrado**, **1080p Desempenho** e **1440p experimental**, com DLSS, geração de quadros 2× e prioridade Alta. Os perfis ainda estão em validação. Consulte o [roteiro e as medições](docs/rtx4060-validation.md).

![Execução do jogo pelo IVlime em uma cena de estacionamento](docs/gameplay-1080p.png)

*Captura real fornecida pelo usuário. A imagem não representa uma promessa de desempenho. / User-provided capture from an actual run. The image is not a performance guarantee.*

## Português

O IVlime é um projeto experimental baseado em [VIctory](https://github.com/Marvisak/VIctory) e [FoxHound](https://github.com/readmet3xt-lab/foxhound), voltado à execução no Windows de uma versão Xbox Series do jogo a partir dos arquivos fornecidos pelo usuário. O launcher organiza a configuração, a preparação de shaders e a inicialização do runtime `victory.exe`. Inicie o jogo pelo **IVlime**.

> **Estado do projeto:** compatibilidade, imagem e desempenho ainda estão em desenvolvimento. A meta de 30 FPS renderizados e a cobertura de 90% dos pipelines observados em cada API não foram comprovadas no roteiro completo da RTX 4060. Quadros gerados não substituem quadros renderizados na medição.

### 🔎 Visão rápida

| Recurso | Situação |
| :--- | :--- |
| 🎮 Launcher | Configuração e inicialização do jogo pelo IVlime |
| 🖥️ APIs gráficas | DirectX 12; Vulkan com bibliotecas separadas |
| ✨ DLSS e Frame Generation | Opções disponíveis; dependem de GPU, driver e componentes compatíveis |
| 🧩 Shaders e pipelines | Tradução, preparação e auditoria em desenvolvimento |
| 📊 Jogabilidade | Os critérios completos de desempenho e estabilidade ainda não foram atingidos |

### 🧭 Como funciona

```mermaid
flowchart LR
    A["Sua cópia do jogo"] --> B["Launcher IVlime"]
    B --> C["Preparação de shaders e pipelines"]
    C --> D["Runtime victory.exe"]
    D --> E["DirectX 12 ou Vulkan"]
    E --> F["Imagem na tela"]
    D -.-> G["Logs e auditoria"]
```

O launcher prepara o que conhece das execuções anteriores. Uma cena nova ainda pode exigir tradução e compilação durante o jogo.

### O que a main oferece

- Launcher Windows para escolher a pasta do jogo, as opções gráficas e iniciar o runtime.
- DirectX 12 como opção padrão e Vulkan por meio de bibliotecas compatíveis instaladas separadamente.
- Opções de resolução, DLSS e geração de quadros, sujeitas à GPU, ao driver e às dependências disponíveis. Selecionar uma opção não comprova sua ativação efetiva.
- Tradução de shaders e preparação antecipada dos pipelines registrados em execuções anteriores. Cenas novas podem descobrir pipelines adicionais e causar travadas; não há garantia de que todos os shaders tenham sido compilados.
- Auditoria opcional para estudar pipelines executados e tempos de quadros. Consulte o [roteiro de validação](docs/rtx4060-validation.md).

As alterações da branch [`rtx4060-pipelines`](https://github.com/spwebfamily-crypto/IVlime-1.0/tree/rtx4060-pipelines) foram integradas à `main`. Seus perfis continuam experimentais e precisam de validação completa.

### Requisitos e preparação

Use Windows 64 bits, GPU e driver compatíveis, espaço para compilação e caches e uma cópia obtida legalmente dos arquivos do jogo. O projeto não distribui o executável nem os dados jogáveis. Para DLSS, são necessários hardware NVIDIA compatível e componentes Streamline instalados separadamente. Frame Generation depende também de GPU e configuração compatíveis; verifique os logs para confirmar a ativação real. Os requisitos variam conforme o recurso.

<a id="downloads"></a>

### 📥 Downloads e dependências / Downloads and dependencies

| Arquivo ou ferramenta | Quando usar | Link oficial |
| :--- | :--- | :--- |
| **Código do IVlime** | Para compilar o launcher e o runtime; veja também as releases caso exista um pacote publicado. | [Repositório IVlime](https://github.com/spwebfamily-crypto/IVlime-1.0) · [Releases](https://github.com/spwebfamily-crypto/IVlime-1.0/releases) |
| **Git para Windows** | Para clonar o repositório; alternativamente, baixe o código ZIP pelo GitHub. | [Git for Windows](https://git-scm.com/download/win) |
| **Rust e Cargo** | Necessários para compilar `victory.exe`. O arquivo `rust-toolchain.toml` seleciona a versão do projeto. | [Instalar Rust com rustup](https://www.rust-lang.org/tools/install) |
| **Visual Studio Build Tools e Windows SDK** | Para compilar o runtime no Windows; selecione **Desenvolvimento para desktop com C++** e o Windows SDK no instalador. | [Build Tools e instruções MSVC](https://learn.microsoft.com/en-us/cpp/overview/acquire-msvc) |
| **Driver da GPU NVIDIA** | Para uma GPU NVIDIA; escolha a versão apropriada ao modelo e ao Windows. | [Drivers NVIDIA](https://www.nvidia.com/Download/index.aspx) |
| **NVIDIA Streamline SDK** | Opcional, necessário para as opções NVIDIA DLSS e Frame Generation do IVlime. | [Downloads oficiais do Streamline](https://github.com/NVIDIA-RTX/Streamline/releases) |
| **vkd3d-proton e DXVK** | Somente para o backend Vulkan; obtenha compilações x64 compatíveis e suas dependências. | [vkd3d-proton](https://github.com/HansKristian-Work/vkd3d-proton/releases) · [DXVK](https://github.com/doitsujin/dxvk/releases) |
| **Cópia do jogo** | Necessária para executar; forneça seus próprios arquivos obtidos legalmente. | Não é distribuída pelo IVlime. |

O launcher é compilado pelo compilador do .NET Framework incluído no Windows, conforme o script do projeto. O DirectX 12 usa o runtime do Windows; o Windows SDK é uma dependência **de compilação**, não um download separado exigido para toda execução.

**DLSS / Frame Generation:** na página de releases do Streamline, baixe o ZIP da versão desejada, extraia o pacote e selecione no launcher, em **Avançado → NVIDIA Streamline**, a pasta x64 que contém `sl.interposer.dll` e os plugins correspondentes. A validação documentada usou o SDK 2.14.16; outras versões não estão necessariamente validadas. Os arquivos binários devem vir do ZIP da release, não apenas do download do código-fonte. A ativação efetiva depende de suporte e deve ser conferida nos logs.

**Vulkan:** conforme o [guia de validação](docs/rtx4060-validation.md), coloque `d3d12.dll` e `d3d12core.dll` do vkd3d-proton e `dxgi.dll` do DXVK, todos x64 e com as dependências da compilação escolhida, em `vulkan-runtime` ao lado do launcher, ou selecione essa pasta pelo launcher. Algumas compilações podem precisar de DLLs adicionais, como `libunwind.dll`; use as dependências correspondentes à distribuição escolhida.

Para compilar, instale Git, Rust com a toolchain fixada no repositório e as ferramentas C++ do Visual Studio. No PowerShell, na raiz do projeto:

```powershell
cargo build --release --locked -p victory
.\scripts\build-launcher.ps1
Copy-Item .\target\release\victory.exe .\target\launcher\victory.exe
```

Abra `target\launcher\IVlime-1.0.exe`, selecione a pasta da sua cópia e ajuste as opções na aba **Gráficos**. Mantenha `victory.exe` ao lado do launcher. Na primeira preparação, a tradução e a compilação podem demorar; atualizações de driver ou do projeto podem exigir nova preparação. Guarde seus saves e caches antes de experimentar configurações diferentes.

Para Vulkan, instale as DLLs x64 de vkd3d-proton e DXVK conforme o [guia de validação](docs/rtx4060-validation.md). A disponibilidade dessa opção não significa que ela esteja validada em todas as máquinas.

### Medições e limitações

Em uma passagem de referência de 63 segundos no estacionamento, com RTX 4060 de 8 GB, i5-14400F, 32 GB de RAM, saída 1080p e DLSS Equilibrado, uma build de referência experimental registrou **10,56 FPS renderizados** e **p95 de 189,7 ms**. É uma única passagem, não um resultado da `main` limpa nem um comparativo repetido; a meta de jogabilidade não foi atingida. O desempenho muda conforme cena, configuração e versão.

| 🔬 Referência | 🎞️ FPS renderizados | ⏱️ p95 do quadro | 💾 Pico de VRAM da placa |
| :--- | ---: | ---: | ---: |
| 1080p · DLSS Equilibrado · 63,2 s | **10,56** | **189,7 ms** | **7.884 MiB** |

#### Gráficos da medição / Measurement charts

Os gráficos comparam a única passagem da build de referência `8fb3545` com os critérios de aceite do roteiro. A meta é uma referência, não outro resultado medido. FPS maiores são melhores; no p95, valores menores são melhores. O p95 indica que 95% dos tempos de quadro registrados ficaram em até esse valor.

The charts compare the single `8fb3545` baseline pass with the route's acceptance thresholds. The target is a reference, not another measured result. Higher FPS is better; lower p95 is better. The p95 means 95% of recorded frame times were at or below that value.

```mermaid
xychart-beta
    title "Rendered FPS / FPS renderizados"
    x-axis ["Measured / Medido", "Target / Meta"]
    y-axis "FPS" 0 --> 35
    bar [10.56, 29.5]
```

```mermaid
xychart-beta
    title "Frame time p95 / Tempo de quadro p95"
    x-axis ["Measured / Medido", "Limit / Limite"]
    y-axis "ms" 0 --> 200
    bar [189.7, 40]
```

<details>
<summary>🌑 Ver uma limitação visual registrada / View a recorded visual limitation</summary>

![Cena 3D escura capturada em execução experimental](docs/dark-scene.png)

*Cena 3D escura observada na execução de referência: um exemplo das limitações visuais ainda investigadas. / A dark 3D scene from the baseline run, showing a visual issue still under investigation.*

</details>

Para uma avaliação reproduzível, use o mesmo save e roteiro, registre as versões de código e driver, separe preparação a frio de gameplay com cache aquecido e meça FPS renderizado, frametime, VRAM e estabilidade. O [roteiro de validação](docs/rtx4060-validation.md) descreve trechos, cobertura e procedimentos. As capturas acima são exemplos reais, não uma comparação de antes e depois.

### Arquivos e contribuição

Não inclua arquivos jogáveis, executáveis, shaders extraídos, caches ou saves em commits. As duas capturas desta página são exceções específicas autorizadas; consulte a [política de arquivos](docs/asset-policy.md). Antes de contribuir, execute `cargo xtask policy` e descreva a versão, as opções e as evidências de cada mudança. O IVlime não é afiliado nem endossado pelos criadores do jogo ou pela NVIDIA.

## English

IVlime is an experimental Windows compatibility project based on [VIctory](https://github.com/Marvisak/VIctory) and [FoxHound](https://github.com/readmet3xt-lab/foxhound). It aims to run an Xbox Series version of the game using files supplied by the user. The launcher manages configuration, shader preparation, and startup of the `victory.exe` runtime. Start the game through **IVlime**.

> **Project status:** compatibility, image quality, and performance remain under development. The targets of 30 rendered FPS and 90% coverage of pipelines observed per API have not been established across the full RTX 4060 test route. Generated frames do not replace rendered frames when measuring performance.

### What main provides

- A Windows launcher for selecting the game folder, graphics settings, and runtime.
- DirectX 12 by default and Vulkan through separately installed compatible libraries.
- Resolution, DLSS, and frame-generation options, subject to compatible hardware, drivers, and dependencies. Selecting an option does not prove that it is active.
- Shader translation and advance preparation of pipelines recorded in earlier runs. New scenes can reveal additional pipelines and cause stutters; compilation of every shader is not guaranteed.
- Optional auditing of executed pipelines and frame times. See the [validation procedure](docs/rtx4060-validation.md).

Changes from the [`rtx4060-pipelines` branch](https://github.com/spwebfamily-crypto/IVlime-1.0/tree/rtx4060-pipelines) have been merged into `main`. Its profiles remain experimental and require full validation.

### Requirements and setup

Use 64-bit Windows, a compatible GPU and driver, enough space for builds and caches, and a legally obtained copy of the game files. The project does not distribute the game executable or playable data. DLSS requires compatible NVIDIA hardware and separately installed Streamline components. Frame Generation also requires compatible hardware and settings; inspect logs to confirm actual activation. Requirements depend on the feature.

The [downloads and dependencies table](#downloads) above links to the IVlime source and releases, Git, Rust, Microsoft C++ build tools, NVIDIA drivers, Streamline, vkd3d-proton, and DXVK. Git, Rust, C++ tools and the Windows SDK are for building; the game files must be supplied separately. DirectX 12 uses the Windows runtime. Streamline is optional for NVIDIA features; download the **release ZIP**, extract it, and select the x64 folder containing `sl.interposer.dll` and its matching plugins under **Advanced → NVIDIA Streamline**. Vulkan additionally requires compatible x64 vkd3d-proton and DXVK DLLs and their matching dependencies as described in the [validation guide](docs/rtx4060-validation.md). Check the logs to confirm feature activation.

Install Git, Rust with the repository's pinned toolchain, and Visual Studio C++ build tools. From the repository root in PowerShell:

```powershell
cargo build --release --locked -p victory
.\scripts\build-launcher.ps1
Copy-Item .\target\release\victory.exe .\target\launcher\victory.exe
```

Open `target\launcher\IVlime-1.0.exe`, select your game folder, and adjust the **Graphics** settings. Keep `victory.exe` next to the launcher. Initial translation and pipeline compilation can take time; driver or project updates may require preparation again. Back up saves and caches before trying different configurations.

For Vulkan, install the x64 vkd3d-proton and DXVK DLLs as described in the [validation guide](docs/rtx4060-validation.md). The option's presence does not imply validation on every machine.

### Measurements and limitations

One 63-second parking-lot baseline on an 8 GB RTX 4060, i5-14400F and 32 GB RAM, at 1080p output with DLSS Balanced, recorded **10.56 rendered FPS** and **189.7 ms p95** on an experimental baseline build. This is a single pass, not a clean `main` result or a repeated comparison; the playability target was not met. Performance varies with scene, settings, and version.

The second image above records a very dark 3D scene from that run, illustrating visual limitations still under investigation. These images are real captures, not a before-and-after comparison.

For reproducible evaluation, use the same save and route, record code and driver versions, separate cold preparation from warm-cache gameplay, and measure rendered FPS, frame time, VRAM, and stability. The [validation guide](docs/rtx4060-validation.md) describes the route, pipeline coverage, and procedures.

### Files and contributions

Do not commit playable game files, executables, extracted shaders, caches, or saves. The two images on this page are specifically authorized exceptions; see the [asset policy](docs/asset-policy.md). Before contributing, run `cargo xtask policy` and describe the version, settings, and evidence for each change. IVlime is not affiliated with or endorsed by the game's creators or NVIDIA.

## Créditos / Credits

- [@spwebfamily-crypto](https://github.com/spwebfamily-crypto) — trabalho no projeto e validação / project work and validation.
- [FoxHound v0.8](https://github.com/readmet3xt-lab/foxhound/tree/4349ab56ef2dc87a183fb4826a6e9b1c3571df2b) — launcher and runtime base.
- [VIctory-NVIDIA](https://github.com/trustno1-coder/VIctory-NVIDIA/tree/829188e969ffd2907e5867c5d9aca29bd91cb1b6) — NVIDIA translation and descriptor work.
- [VIctory](https://github.com/Marvisak/VIctory) — upstream compatibility project.
- [vkd3d-proton](https://github.com/HansKristian-Work/vkd3d-proton) and [DXVK](https://github.com/doitsujin/dxvk) — Vulkan graphics layers.

See the repository's license files for applicable project and third-party terms.
