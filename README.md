# 🎮⚽ Assistente Técnico com IA (Voz em Tempo Real)

Este projeto é um assistente técnico virtual baseado em IA, desenvolvido em C#, que simula a experiência de ter um auxiliar técnico ao seu lado durante uma partida de futebol.

A aplicação permite uma conversa em tempo real por voz, onde o usuário (treinador) descreve o que está acontecendo no jogo e recebe sugestões táticas inteligentes, como se estivesse em um banco de reservas com uma comissão técnica profissional.

---

## 🧠 Como funciona

O sistema segue o fluxo:

Microfone → Speech-to-Text → IA → Resposta → Text-to-Speech → Áudio

* 🎤 O usuário fala no microfone
* 🧠 A IA interpreta o contexto da partida
* 💬 Gera uma resposta estratégica
* 🔊 O assistente responde com voz

---

## 🎯 Objetivo

Criar um copiloto tático que ajude na tomada de decisões durante partidas, simulando uma conversa real entre treinador e assistente técnico.

Diferente de sistemas automatizados, este projeto foca em respostas naturais, variáveis e não robóticas, proporcionando uma experiência mais realista e imersiva.

---

## ⚙️ Tecnologias utilizadas

* C# (.NET)
* Integração com API de IA (ex: OpenAI)
* Speech-to-Text (Whisper / Azure)
* Text-to-Speech (System.Speech / ElevenLabs)

---

## 🧩 Arquitetura

O projeto foi estruturado de forma modular:

* **Core** → Gerenciamento do fluxo principal
* **Services** → Integrações (IA, voz, etc.)
* **Models** → Estrutura de dados
* **Utils** → Construção de prompts e lógica auxiliar
* **Config** → Configurações e chaves

---

## 💡 Diferenciais

* Conversa por voz em tempo real
* IA com comportamento humano (não robótica)
* Respostas contextuais e variáveis
* Estrutura pronta para expansão (overlay, análise de jogo, etc.)

---

## 🚀 Possíveis evoluções

* Integração com captura de dados do jogo
* Overlay enquanto joga
* Perfis de assistente (ofensivo, defensivo, analítico)
* Análise automática de partidas com visão computacional

---

## 👨‍💻 Autor

Desenvolvido como projeto de estudo e exploração de IA aplicada a jogos e tomada de decisão em tempo real.

---

## ⚠️ Observação

Este projeto não analisa diretamente o jogo. Todas as respostas são baseadas nas informações fornecidas pelo usuário durante a conversa.

---

Se você curtiu a ideia, fique à vontade para contribuir ou sugerir melhorias 🚀
