# Validação na RTX 4060

Use o executável do launcher junto de `victory.exe`. Defina a pasta do jogo na interface ou com `--game <pasta>`. O **DirectX 12** carrega o runtime do Windows. Para **Vulkan**, coloque as DLLs x64 de vkd3d-proton (`d3d12.dll`, `d3d12core.dll`) e DXVK (`dxgi.dll`), com as dependências da compilação escolhida, em `vulkan-runtime` ao lado do launcher. Também é possível selecionar o diretório com `--vulkan-dir <pasta>`. Use arquivos de uma compilação conhecida. Na máquina de teste, o modo Vulkan também precisou de `libunwind.dll`.

O launcher confirma a criação do dispositivo antes de preparar os shaders. `--backend d3d12` e `--backend vulkan` escolhem a API. `--prepare` prepara os caches sem iniciar o jogo. O launcher guarda configurações, caches, saves e logs em `%LOCALAPPDATA%\FoxHound-RTX4060`. Para comparar um trecho salvo, copie os arquivos do save para a pasta de dados do perfil selecionado com o original fechado.

## Cobertura de pipelines

1. Ative **Pipeline audit** ou use `--audit`. Use o mesmo save, Series S, mesmas opções de imagem e geração de quadros desligada nas APIs. Separe a primeira execução e a cutscene dos trechos medidos.
2. Faça três passagens de 60 s em cada trecho. Cubra interior, rua com tráfego e costa ou água. Guarde os logs de todas as passagens e as capturas de imagem. Inclua o FoxHound v0.8 com a mesma instrumentação na descoberta. Para obter essa referência, aplique o commit de instrumentação `72a198db` sobre o tag v0.8 em uma cópia de trabalho e compile com a toolchain do projeto.
3. Congele a lista de referência com `Measure-PipelineCoverage.ps1 -Reference referência.txt -DiscoveryLogs <logs da descoberta>`. Use os logs da rodada independente de aceite em `-DirectXLogs` e `-VulkanLogs` com a mesma `-Reference`.
4. Opcionalmente, passe `-Segments` com um arquivo JSON contendo uma lista de objetos `Name`, `Log`, `Start` e `End`. Use timestamps ISO 8601 nos limites de cada trecho. O relatório calcula FPS renderizado e p95 pelos intervalos registrados. Registre também o tempo de cutscene, a VRAM e 20 minutos de gameplay contínuo por API.

Um pipeline conta quando uma lista que registrou um draw ou dispatch com ele conclui o fence sem perda do dispositivo. Usos indiretos podem ter contagem zero no buffer de argumentos. Inspecione as capturas para confirmar o resultado visual. Métodos de criação sem identidade de pipeline são listados à parte. A lista mede os pipelines observados no roteiro, e a aprovação requer 90% por API e ausência de novos defeitos visíveis.

## Perfis DirectX 12 com DLSS

Na RTX 4060 desktop, o launcher oferece **1080p Perf.**, **1080p Eq.** e
**1440p Exp.**. As predefinições selecionam DirectX 12, geração de quadros 2×
e prioridade Alta. Para comparar os dois modos em 1440p, altere só DLSS na
aba Gráficos. Use a mesma pasta do Streamline e o mesmo save nas duas builds.

Defina a variável de ambiente `IVLIME_HOME` para uma pasta absoluta
exclusiva do ensaio antes de abrir o launcher. A pasta recebe as preferências,
os saves, os logs e os caches padrão. Para a referência e o candidato, faça
cópias independentes do mesmo save com o jogo fechado. Selecione cada perfil
pelo launcher e abra com **Jogar** ou `IVlime-1.0.exe --play --audit`.

Confirme no log a saída efetiva, a resolução interna e o modo DLSS quando a
primeira avaliação ocorrer. A linha da geração de quadros deve registrar
uma interpolação solicitada por quadro, estado 0 e contagens de apresentação.
O p95 e os FPS renderizados vêm de `frame-audit`. Use apenas o intervalo
do trecho que aparece na captura e indique se houve navegação no jogo.
Uma medição só DirectX 12 pode omitir `-VulkanLogs`.

Registre os picos de VRAM dedicada e compartilhada nas amostras DXGI do log.
Registre separadamente a VRAM total da placa, carga, temperatura e clock de
GPU com `nvidia-smi --query-gpu=memory.used,utilization.gpu,temperature.gpu,clocks.current.graphics --format=csv -l 1`.
Colete memória do processo, CPU e prioridade nas mesmas janelas de tempo.

Na preparação, compare as linhas finais de tradução e de `pipeline book outcomes`.
O livro registra pipelines vistos em sessões anteriores. O arquivo local
`warm-results.txt` registra o resultado da compilação por versão e inclui
exclusões, recusas e falhas. A cobertura em jogo é medida pelos fences
concluídos. Mantenha capturas e logs brutos na pasta local de validação.

## Medições locais de 1 de dezembro de 2026

Hardware do ensaio: RTX 4060 de 8 GB com driver 621.40, i5-14400F, 32 GB
de RAM e Streamline 2.14.16. A referência `8fb3545` usou o IVlime
com cache e save copiados para uma pasta dedicada. A única alteração no
launcher de referência permitiu escolher a pasta isolada.

| Referência DirectX 12 | Duração | FPS renderizados | p95 | VRAM da placa, pico |
| --- | ---: | ---: | ---: | ---: |
| 1080p Equilibrado, estacionamento | 63,2 s | 10,56 | 189,7 ms | 7.884 MiB |

A primeira avaliação DLSS registrou cena de 1113 × 626 e saída de
1920 × 1080. O Streamline registrou um quadro interpolado solicitado por
quadro renderizado e, em amostras estáveis, duas apresentações por quadro.
Na janela medida, o pico da memória residente do processo foi 20.798 MiB,
a carga média de CPU foi 67,0% da capacidade lógica e a temperatura máxima
da GPU foi 49,5 °C. A VRAM da tabela é o total da placa via NVIDIA SMI.

A preparação da referência encontrou 25.985 containers de shader.
25.765 foram traduzidos ou já estavam no cache. Das 220 falhas, 198 eram
containers sem estágio traduzível pelo caminho atual, 21 exigiam uma
tradução Wave64 para Wave32 e uma envolvia uma máscara de lanes lida como
dado. O livro de pipelines tinha 83.675 registros na preparação.
A auditoria dessa primeira sessão pediu 2.613 identidades e registrou
2.160 concluídas. Essa amostra é de descoberta. A cobertura de aceite
depende de uma rodada independente com a referência congelada.

A skill REA 6.7.0 identificou o executável local como PE x64 e registrou
a identidade do arquivo. O diagnóstico de Wave64 veio das mensagens do
tradutor no runtime. O host D3D12 informou waves de 32 lanes.

## Memória e armazenamento

O IVlime usa o orçamento DXGI para gerenciar cópias de texturas e buffers.
Quando a margem de VRAM para prefetch se esgota, a passagem especulativa
pode criar texturas na memória compartilhada disponível e reavalia o espaço
após cada 32 MiB de uploads. A leitura da memória compartilhada pela GPU
passa pelo barramento e seu custo deve ser medido em jogo.

O teste `victory.exe backend-check d3d12` informa se o driver oferece heaps
GPU upload. Eles são uma possibilidade de acesso da CPU à memória da GPU.
O caminho de buffers mapeados continua configurável e requer validação de
desempenho e integridade para cada uso.

O IVlime implementa as filas de armazenamento solicitadas pelo jogo Xbox.
Os fluxos zlib e BCPack são descomprimidos na CPU. Os buffers temporários
dos workers são reutilizados e os dados válidos são sobrescritos antes de
serem lidos. Um ensaio sintético com 256 MiB agregados em blocos de 256 KiB
mediu medianas de 9,07 ms antes e 4,86 ms depois nessa etapa de memória.
O resultado não mede o tempo total de carregamento ou o FPS no jogo.

O shader `6b82bc7d22016cb5` continua sem tradução Wave32. Ele declara
32 KiB de LDS e precisa de memória temporária adicional para sincronizar as
metades da wave. O tradutor recusa programas cujo LDS, incluindo o espaço
de sincronização, excede o limite de 32 KiB.
