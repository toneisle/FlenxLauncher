# FlenxLauncher

Launcher para Minecraft Bedrock no Windows x64, com interface em português, perfis salvos, sincronização por pasta compartilhada e controles para abrir múltiplas janelas.

## Baixar e instalar

Baixe **FlenxLauncher-Setup.exe** na [release v1.0.0](https://github.com/toneisle/FlenxLauncher/releases/tag/v1.0.0), abra o arquivo, escolha uma pasta e clique em **Instalar**. Ao terminar, clique em **Abrir launcher**.

O instalador contém os arquivos locais do Bedrock **1.26.7003.0** e tem aproximadamente **1,34 GB**. O login e os serviços online dependem da conta Microsoft, licença do Minecraft e componentes Xbox/Gaming Services no Windows.

O instalador está sem assinatura digital. A extração, a correspondência dos arquivos e a abertura do Bedrock foram verificadas no PC de desenvolvimento. A execução em um PC novo com dependências diferentes ainda precisa de teste.

## Desempenho

Abra o jogo uma vez, feche todas as janelas do Bedrock e use **Desempenho → Aplicar preset leve**. O preset reduz a renderização para até 8 chunks e desativa nuvens e alguns efeitos visuais. **Restaurar gráficos** recupera o backup completo de options.txt anterior à primeira aplicação. O ganho de FPS depende do hardware.

## Contas e instâncias

Em **Conta**, salve os gamertags e escolha uma pasta compartilhada para sincronizar a lista entre PCs.

Em **Instâncias**, escolha uma janela para abrir, trazer para frente ou reiniciar com a conta atual do Xbox. Os gamertags salvos são referências locais. As janelas usam os serviços Xbox do usuário do Windows e sair pelo app Xbox afeta os jogos abertos. Duas contas online independentes no mesmo usuário ainda não foram obtidas.

## Compilar

O projeto usa C# e WPF com o compilador do .NET Framework instalado no Windows.

~~~powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Build.ps1
~~~

O código do instalador está em installer/. Para reconstruí-lo, forneça uma pasta local do Bedrock e um caminho para o ZIP intermediário.

~~~powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\installer\Build-Setup.ps1 -GameFolder "D:\MinecraftBedrock" -PayloadPath "D:\Build\payload.zip"
~~~

Os fontes do launcher e do instalador estão neste repositório. O executável de distribuição fica na release.
