# Win TV

Win TV é um programa para Windows que reproduz listas IPTV. Você assiste aos canais na própria janela do programa, navega pelas categorias em árvore e acompanha o guia de programação.

## Recursos

- **Três formas de carregar sua lista:**
  - servidor com usuário e senha (padrão Xtream Codes);
  - link de lista M3U;
  - arquivo M3U salvo no computador (também é possível arrastar o arquivo para a janela).
- **Preenchimento automático a partir do link:** cole o link recebido do provedor e o programa identifica o servidor, o usuário e a senha.
- **TV ao vivo, filmes e séries**, organizados em árvore de categorias. Nomes como "Esportes | Futebol" viram subcategorias.
- **Guia de programação (EPG):** mostra o que está passando agora, o próximo programa e a grade completa do canal. O guia é obtido automaticamente do servidor ou da lista, ou de um endereço que você informar (XMLTV, compactado ou não).
- **Atualização automática** da lista e do guia, com intervalos que você escolhe. A atualização acontece em segundo plano, sem travar a janela e sem interromper o canal que está passando.
- **Player integrado**, com pausa, troca de canal, volume, modo sem som e tela cheia. Se a transmissão cair, o programa tenta reconectar sozinho.
- **Busca de canais** por nome, sem diferenciar maiúsculas e acentos.
- **Acessível com leitores de tela** (NVDA, JAWS e Narrador) e totalmente utilizável pelo teclado.

## Requisitos

- Windows 10 ou Windows 11, 64 bits.
- Não é preciso instalar mais nada: tudo o que o programa precisa já vem no pacote.

## Como instalar

1. Abra a página de [Releases](https://github.com/ericoamico/win_tv/releases/latest) e baixe o arquivo **win-tv.zip**.
2. Extraia o arquivo em uma pasta de sua preferência.
3. Abra a pasta extraída e execute **WinTv.exe**.

Se o Windows mostrar o aviso "O Windows protegeu o computador", clique em **Mais informações** e depois em **Executar assim mesmo**.

Para atualizar, baixe a versão mais recente e substitua os arquivos da pasta. Suas configurações são mantidas.

## Primeiros passos

Na primeira vez, a janela **Configurar lista** abre automaticamente. Depois, ela fica em **Arquivo > Configurar lista** (Ctrl+O).

1. Escolha como você recebeu a lista:
   - **Servidor com usuário e senha:** informe o endereço do servidor (por exemplo, `http://servidor.com:8080`), o usuário e a senha. Marque se quer incluir filmes e séries.
   - **Link de lista M3U:** cole o endereço da lista.
   - **Arquivo M3U no computador:** clique em **Procurar** e escolha o arquivo.
2. Para preencher mais rápido, cole em **Link ou mensagem do provedor** a mensagem inteira que você recebeu (com as linhas "Usuário", "Senha" e "URL") ou um link completo como `http://servidor:8080/get.php?username=USUARIO&password=SENHA&type=m3u_plus`, e clique em **Preencher**. Campos como "Código" não são necessários e podem ser ignorados.
3. Se quiser, informe um endereço de guia de programação. Deixe em branco para usar o guia da própria lista.
4. Escolha de quanto em quanto tempo a lista e o guia são atualizados.
5. Clique em **Testar conexão** para conferir os dados e depois em **Salvar**.

## Usando o programa

A janela tem três áreas:

- **Categorias** (à esquerda): a árvore com as categorias da lista. Ao escolher uma categoria, os canais dela aparecem ao lado.
- **Canais** (no centro): a lista de canais com o programa que está passando agora. Pressione **Enter** ou dê um clique duplo para assistir. Em uma série, Enter mostra os episódios; **Backspace** ou o botão **Voltar** retorna.
- **Player e guia** (à direita): o vídeo, os controles de reprodução, o programa atual com o próximo e a grade do canal selecionado com os detalhes de cada programa.

Para atualizar na hora, use **Arquivo > Atualizar lista** (F5) ou **Arquivo > Atualizar guia de programação** (Ctrl+F5).

## Atalhos de teclado

| Atalho | Ação |
| --- | --- |
| Ctrl+1 | Ir para as categorias |
| Ctrl+2 | Ir para a lista de canais |
| Ctrl+3 | Ir para o guia de programação |
| Ctrl+4 | Ir para os controles do player |
| Ctrl+F | Buscar canal |
| Enter | Assistir o canal selecionado |
| Ctrl+P | Pausar ou continuar |
| Ctrl+S | Parar |
| Ctrl+Page Down | Próximo canal |
| Ctrl+Page Up | Canal anterior |
| Ctrl+Seta para cima | Aumentar o volume |
| Ctrl+Seta para baixo | Diminuir o volume |
| Ctrl+M | Ativar ou desativar o som |
| F11 ou clique duplo no vídeo | Tela cheia |
| Esc | Sair da tela cheia |
| Ctrl+I | Ouvir o que está passando agora e o próximo programa |
| Ctrl+O | Configurar a lista |
| Ctrl+Shift+O | Abrir um arquivo de lista |
| F5 | Atualizar a lista |
| Ctrl+F5 | Atualizar o guia de programação |
| F1 | Mostrar os atalhos |

## Acessibilidade

- Todos os botões, campos e listas têm nomes descritivos para leitores de tela.
- Ao navegar pela lista de canais, o leitor anuncia o nome do canal e o programa que está passando.
- Mudanças importantes, como "Reproduzindo", "Lista carregada" ou falhas de conexão, são anunciadas automaticamente, inclusive em tela cheia.
- Ctrl+I lê o programa atual e o próximo sem precisar sair do lugar.
- O programa segue as cores do Windows, inclusive os temas de alto contraste.

## Suas configurações

As configurações ficam em `%AppData%\WinTv\settings.json`. A senha é protegida com a sua conta do Windows e não fica gravada em texto puro.

Na mesma pasta fica o arquivo `registro.txt`, com detalhes técnicos de falhas de conexão que ajudam a resolver problemas. Usuários e senhas não são gravados nele. Para abrir a pasta, use **Ajuda > Abrir pasta de configurações e registro**.

## Problemas comuns

- **"Usuário ou senha incorretos" ou "O servidor recusou o acesso":** confira os dados com o seu provedor. Lembre-se de que maiúsculas e minúsculas fazem diferença e não confunda a senha com outros dados da mensagem, como o "código" usado por alguns aplicativos.
- **"A assinatura expirou":** entre em contato com o seu provedor.
- **O canal não abre:** o canal pode estar fora do ar. Tente outro canal ou atualize a lista (F5).
- **O guia não aparece:** nem toda lista oferece guia de programação. Você pode indicar o endereço de um guia XMLTV na janela Configurar lista.
- **O provedor exige um aplicativo específico:** em **Configurar lista > Opções avançadas**, informe a identificação (User-Agent) indicada pelo provedor.

## Aviso

O Win TV não fornece nenhum canal ou conteúdo. Ele apenas reproduz as listas que você informar. Use somente listas que você tem direito de acessar.

A reprodução de vídeo usa o [VLC](https://www.videolan.org/) (LibVLC), distribuído sob a licença LGPL.
