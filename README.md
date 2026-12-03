# Reminder

Assistente de lembretes para Windows 11 x64. A agenda fica no computador e o Reminder continua na bandeja quando a janela é fechada.

## Baixar para Windows

**[Baixar o Reminder 2.1.3 para Windows 11 x64](https://github.com/Nathansparapan/Reminder/releases/download/v2.1.3/Instalar-Reminder-2.1.3.exe)**

O instalador e o manual de referência estão na [página da versão 2.1.3](https://github.com/Nathansparapan/Reminder/releases/tag/v2.1.3).

![Agenda do Reminder em tema claro com lembretes de exemplo](reminder-agenda.png)

## Instalar e usar

1. Se estiver atualizando, clique com o botão direito no ícone da bandeja e escolha **Encerrar Reminder**.
2. Abra o instalador baixado acima e confirme a solicitação do Windows usando a conta que utiliza o Reminder. Após a instalação ou atualização, o executável abre o Reminder com o guia **Como usar**. Se você iniciou o EXE como administrador, abra o Reminder pelo menu Iniciar ao concluir. Nos próximos logins, o atalho da pasta **Inicializar** abre o Reminder na bandeja.
3. Digite a tarefa e escolha a data, a hora e a prioridade. Digite `0212`, `02 12` ou `02/12` para completar a data com o ano atual do Windows. Digite `1755` para preencher `17:55` ou `17` para preencher `17:00`. Pressione **Enter** ou saia do campo para completar o formato. Se escrever uma frase com horário, clique em **Interpretar frase** para preencher os campos. Confira os dados e clique em **Agendar lembrete**.
4. Na agenda, os cartões mostram o horário e a prioridade. Selecione um cartão para editar, concluir ou excluir o lembrete.

Na primeira abertura, o Reminder mostra o guia **Como usar** dentro da janela principal. Escolha uma etapa na navegação lateral ou use **Voltar** e **Avançar**. Nas etapas de texto e voz, você pode copiar a frase de exemplo. Clique em **Fechar guia** para voltar à agenda. Para consultar o mesmo guia novamente, clique em **Ajuda**, pressione **F1** ou use **Ajuda** no menu da bandeja.

### Instalação do MSI pela equipe de TI

O arquivo MSI é gerado separadamente ao compilar o projeto e não é necessário para instalar pela release. Para executá-lo diretamente, inicie o Windows Installer em um terminal já elevado na conta que usa o Reminder. Isso vale especialmente para atualizações de versões antigas, cuja remoção pode falhar com 2503 se a sessão de instalação for iniciada sem elevação.

```powershell
msiexec.exe /i ".\dist\Reminder-2.1.3.msi" /norestart /L*v "$env:TEMP\Reminder-install.log"
```

O MSI mostra somente a interface de instalação do Windows e cria o atalho `Reminder.lnk` na pasta **Inicializar** da conta que efetuou a instalação. Depois de instalar pelo MSI, abra o Reminder pelo menu Iniciar. O guia aparece dentro do aplicativo na primeira vez que você abre a agenda dessa versão.

## Tema da interface

Abra **Configurações** pelo cabeçalho da agenda ou pelo menu da bandeja. Em **Tema da interface**, selecione **Claro** ou **Escuro** e salve. A escolha é salva para sua conta e também se aplica às janelas de captura, configurações e alerta.

## Gravar um lembrete por voz

Abra **Configurações** na janela do Reminder ou no menu do ícone da bandeja. Em **Entrada de áudio**, escolha um microfone específico ou mantenha o padrão do Windows. Clique em **Atualizar** se tiver acabado de conectar um dispositivo. A configuração vale somente para o Reminder.

O atalho inicial é **Ctrl + Shift + F9**. É possível mudar a combinação ou desativá-la nas configurações. Pressione o atalho uma vez para abrir a janela e iniciar a gravação. Fale a tarefa e pressione o atalho de novo ou clique em **Terminar gravação**. Você também pode iniciar pelo botão **Gravar por voz** na janela ou na bandeja.

O Reminder preenche a agenda para revisão. Confira a data, a hora e a prioridade e clique em **Confirmar lembrete**. Quando você informa apenas a hora, a proposta usa a data de hoje. Se a hora já passou ou não foi reconhecida, o campo fica vazio para você preencher. A prioridade padrão é **Normal**.

Exemplos de frases

- “Retornar chamado amanhã às 14h, prioridade alta.”
- “Me lembre de revisar a fila em cinco minutos.”
- “Enviar relatório dia 02/12/2026 às 16:30, prioridade normal.”

A gravação é iniciada sob demanda, fica em memória e tem limite de 45 segundos. A transcrição em português roda sem internet com o Whisper incluído no MSI. A função de voz usa o Microsoft Visual C++ Redistributable v14 (x64). Caso ele não esteja instalado no computador, use o pacote oficial da Microsoft. [Visual C++ Redistributable](https://learn.microsoft.com/pt-br/cpp/windows/latest-supported-vc-redist) · [whisper.cpp](https://github.com/ggml-org/whisper.cpp)

## Alertas

Quando chega a hora, o Reminder mostra um alerta no canto da tela com opções para **Adiar**, **Concluir** ou **Abrir agenda**. Você pode adiar por 5, 10, 15, 30 ou 60 minutos. Se houver vários lembretes vencidos, o de maior prioridade aparece primeiro.

O aplicativo usa o relógio e o fuso horário do Windows. Para receber os alertas, mantenha o Reminder ativo na bandeja. Se o aplicativo estiver encerrado ou o computador ficar desligado na hora marcada, os lembretes pendentes aparecem quando o Reminder voltar a rodar.

O aviso sonoro repete a cada 12 segundos, ou a cada 8 segundos se a prioridade for alta. Use **Adiar** ou **Concluir** para interrompê-lo. Em **Configurações**, é possível ouvir uma amostra ou desativar o som. O Reminder usa o volume e a saída de áudio do Windows.

## Banco de dados SQLite

O caminho padrão é `%LOCALAPPDATA%\Reminder\Dados\lembretes.db`. Ao atualizar de uma versão que usava XML, o aplicativo importa os pendentes e concluídos na primeira abertura. A importação é feita uma vez e o `lembretes.xml` original permanece na pasta como backup da migração. O MSI preserva a agenda durante a atualização e a desinstalação.

Para mudar o caminho, encerre o Reminder pela bandeja e copie o arquivo `lembretes.db` para o destino. Abra o aplicativo e vá a **Configurações → Banco de dados…**. Digite o caminho completo ou selecione o arquivo com **Procurar…**. Clique em **Salvar caminho** para validar o arquivo e passar a usá-lo. A opção **Usar caminho padrão** preenche o endereço local para você salvar. A troca de caminho abre a agenda selecionada sem mesclar dados entre os arquivos.

O destino pode ser uma pasta de rede, como `\\servidor\pasta\lembretes.db`. A conta do Windows precisa de permissão de leitura e gravação na pasta, pois o SQLite pode criar arquivos auxiliares durante a gravação. Use uma instância do Reminder por arquivo e um compartilhamento com bloqueios de arquivo confiáveis. Se o banco estiver inacessível, o Reminder avisa, pausa a verificação dos vencimentos e tenta reconectar. Para voltar ao arquivo local original depois de movê-lo, copie o banco de volta com o Reminder encerrado. [SQLite em sistemas de arquivos de rede](https://www.sqlite.org/useovernet.html)

## Compilar

No Windows, execute na pasta do projeto:

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\build.ps1 -Test
```

Para preparar uma nova versão, atualize o número e o `ProductCode` em `release.psd1`. O `UpgradeCode` do Reminder é mantido para identificar as instalações anteriores.

O script usa o SDK do .NET 10 e as ferramentas do Windows. A agenda, o guia e os alertas usam WPF, e o runtime do .NET 10 x64 acompanha o aplicativo. Na primeira compilação, ele baixa o motor de voz, o modelo e as licenças MIT para `build\voice-download\` e verifica seus hashes SHA-256. Cada compilação gera o MSI e o instalador com o MSI incorporado em `dist\`. Os instaladores desta versão não têm assinatura digital.
