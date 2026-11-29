# Validação na RTX 4060

Use o executável do launcher junto de `victory.exe`. Defina a pasta do jogo na interface ou com `--game <pasta>`. O **DirectX 12** carrega o runtime do Windows. Para **Vulkan**, coloque as DLLs x64 de vkd3d-proton (`d3d12.dll`, `d3d12core.dll`) e DXVK (`dxgi.dll`), com as dependências da compilação escolhida, em `vulkan-runtime` ao lado do launcher. Também é possível selecionar o diretório com `--vulkan-dir <pasta>`. Use arquivos de uma compilação conhecida. Na máquina de teste, o modo Vulkan também precisou de `libunwind.dll`.

O launcher confirma a criação do dispositivo antes de preparar os shaders. `--backend d3d12` e `--backend vulkan` escolhem a API. `--prepare` prepara os caches sem iniciar o jogo. O launcher guarda configurações, caches, saves e logs em `%LOCALAPPDATA%\FoxHound-RTX4060`. Para comparar um trecho salvo, copie os arquivos do save para a pasta de dados do perfil selecionado com o original fechado.

## Cobertura de pipelines

1. Ative **Pipeline audit** ou use `--audit`. Use o mesmo save, Series S, mesmas opções de imagem e geração de quadros desligada nas APIs. Separe a primeira execução e a cutscene dos trechos medidos.
2. Faça três passagens de 60 s em cada trecho. Cubra interior, rua com tráfego e costa ou água. Guarde os logs de todas as passagens e as capturas de imagem. Inclua o FoxHound v0.8 com a mesma instrumentação na descoberta. Para obter essa referência, aplique o commit de instrumentação `72a198db` sobre o tag v0.8 em uma cópia de trabalho e compile com a toolchain do projeto.
3. Congele a lista de referência com `Measure-PipelineCoverage.ps1 -Reference referência.txt -DiscoveryLogs <logs da descoberta>`. Use os logs da rodada independente de aceite em `-DirectXLogs` e `-VulkanLogs` com a mesma `-Reference`.
4. Opcionalmente, passe `-Segments` com um arquivo JSON contendo uma lista de objetos `Name`, `Log`, `Start` e `End`. Use timestamps ISO 8601 nos limites de cada trecho. O relatório calcula FPS renderizado e p95 pelos intervalos registrados. Registre também o tempo de cutscene, a VRAM e 20 minutos de gameplay contínuo por API.

Um pipeline conta quando uma lista que registrou um draw ou dispatch com ele conclui o fence sem perda do dispositivo. Usos indiretos podem ter contagem zero no buffer de argumentos. Inspecione as capturas para confirmar o resultado visual. Métodos de criação sem identidade de pipeline são listados à parte. A lista mede os pipelines observados no roteiro, e a aprovação requer 90% por API e ausência de novos defeitos visíveis.
