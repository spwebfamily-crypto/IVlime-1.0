# IVlime 1.0

Camada de compatibilidade experimental para Windows · Experimental compatibility layer for Windows

[Português](#português) · [English](#english) · [Validação / Validation](docs/rtx4060-validation.md)

![Execução do jogo pelo IVlime em uma cena de estacionamento](docs/gameplay-1080p.png)

*Captura real fornecida pelo usuário. A imagem não representa uma promessa de desempenho. / User-provided capture from an actual run. The image is not a performance guarantee.*

## Português

O IVlime é um projeto experimental baseado em [VIctory](https://github.com/Marvisak/VIctory) e [FoxHound](https://github.com/readmet3xt-lab/foxhound), voltado à execução no Windows de uma versão Xbox Series do jogo a partir dos arquivos fornecidos pelo usuário. O launcher organiza a configuração, a preparação de shaders e a inicialização do runtime `victory.exe`. Inicie o jogo pelo **IVlime**.

> **Estado do projeto:** compatibilidade, imagem e desempenho ainda estão em desenvolvimento. A meta de 30 FPS renderizados e a cobertura de 90% dos pipelines observados em cada API não foram comprovadas no roteiro completo da RTX 4060. Quadros gerados não substituem quadros renderizados na medição.

### O que a main oferece

- Launcher Windows para escolher a pasta do jogo, as opções gráficas e iniciar o runtime.
- DirectX 12 como opção padrão e Vulkan por meio de bibliotecas compatíveis instaladas separadamente.
- Opções de resolução, DLSS e geração de quadros, sujeitas à GPU, ao driver e às dependências disponíveis. Selecionar uma opção não comprova sua ativação efetiva.
- Tradução de shaders e preparação antecipada dos pipelines registrados em execuções anteriores. Cenas novas podem descobrir pipelines adicionais e causar travadas; não há garantia de que todos os shaders tenham sido compilados.
- Auditoria opcional para estudar pipelines executados e tempos de quadros. Consulte o [roteiro de validação](docs/rtx4060-validation.md).

O launcher oferece perfis experimentais DirectX 12 para RTX 4060 em 1080p Equilibrado, 1080p Desempenho e 1440p, com solicitação de DLSS, geração de quadros 2× e prioridade Alta. Os perfis ainda precisam passar pelo roteiro completo de validação. As alterações da branch [`rtx4060-pipelines`](https://github.com/spwebfamily-crypto/IVlime-1.0/tree/rtx4060-pipelines) foram integradas à `main`.

### Requisitos e preparação

Use Windows 64 bits, GPU e driver compatíveis, espaço para compilação e caches e uma cópia obtida legalmente dos arquivos do jogo. O projeto não distribui o executável nem os dados jogáveis. Para DLSS, são necessários hardware NVIDIA compatível e componentes Streamline instalados separadamente. Frame Generation depende também de GPU e configuração compatíveis; verifique os logs para confirmar a ativação real. Os requisitos variam conforme o recurso.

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

![Cena 3D escura capturada em execução experimental](docs/dark-scene.png)

*Cena 3D escura observada na execução de referência: um exemplo das limitações visuais ainda investigadas.*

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

The launcher offers experimental RTX 4060 DirectX 12 profiles for 1080p Balanced, 1080p Performance, and 1440p, requesting DLSS, 2× frame generation, and High process priority. These profiles still require the complete validation route. Changes from the [`rtx4060-pipelines` branch](https://github.com/spwebfamily-crypto/IVlime-1.0/tree/rtx4060-pipelines) have been merged into `main`.

### Requirements and setup

Use 64-bit Windows, a compatible GPU and driver, enough space for builds and caches, and a legally obtained copy of the game files. The project does not distribute the game executable or playable data. DLSS requires compatible NVIDIA hardware and separately installed Streamline components. Frame Generation also requires compatible hardware and settings; inspect logs to confirm actual activation. Requirements depend on the feature.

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

- [FoxHound v0.8](https://github.com/readmet3xt-lab/foxhound/tree/4349ab56ef2dc87a183fb4826a6e9b1c3571df2b) — launcher and runtime base.
- [VIctory-NVIDIA](https://github.com/trustno1-coder/VIctory-NVIDIA/tree/829188e969ffd2907e5867c5d9aca29bd91cb1b6) — NVIDIA translation and descriptor work.
- [VIctory](https://github.com/Marvisak/VIctory) — upstream compatibility project.
- [vkd3d-proton](https://github.com/HansKristian-Work/vkd3d-proton) and [DXVK](https://github.com/doitsujin/dxvk) — Vulkan graphics layers.

See the repository's license files for applicable project and third-party terms.
