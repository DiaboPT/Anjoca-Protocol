using System.Collections.Generic;
using System.Text.RegularExpressions;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using UnityEngine.Video;

// Ecrã das zonas de demonstração (ZonaDemonstracao). Só um na cena.
// Se não o puseres na cena, a primeira zona cria-o sozinha, com os valores por defeito.
// Põe-no à mão (num objeto vazio chamado "EcraDemonstracao") só se quiseres mudar teclas, sons ou cores.
//
// Enquanto está aberto:
//  - o jogo pára (Time.timeScale a 0) e o som do jogo fica em pausa;
//  - os scripts do jogador da lista Scripts Desligar ficam desligados. É preciso, porque o Update dos scripts
//    continua a correr com o jogo parado e o olhar com o rato não usa o tempo: sem isto a câmara rodava,
//    a arma disparava e as teclas 1 a 5 ligavam aprimoramentos;
//  - [Enter] passa à página seguinte e fecha na última; as setas andam entre páginas.
// Cada página tem um ou dois elementos (imagem ou vídeo, com texto por baixo). Com dois, ficam lado a lado
// e encolhem num ecrã mais estreito; o som do vídeo (se Som Videos estiver ligado) é só o do elemento da esquerda.
//    O E e o Espaço ficam de fora de propósito (abrem portas, sabotam quadros, sobem as torres de vigia).
// O ecrã é criado por este script quando é preciso: não é preciso montar nada no Canvas.
// Os vídeos usam o tempo sem escala (Unscaled Game Time), senão também ficavam parados.
// Guia: explicacoes/Zonas_Demonstracao.md
public class EcraDemonstracao : MonoBehaviour
{
   [Header("Teclas")]
   public Key teclaContinuar = Key.Enter;      // o Enter do teclado numérico também conta
   public Key teclaAnterior = Key.LeftArrow;
   public Key teclaSeguinte = Key.RightArrow;
   [Tooltip("Segundos com o ecrã aberto antes de as teclas funcionarem (para não o fechar sem querer)")]
   public float tempoMinimo = 0.4f;

   [Header("Som")]
   [Tooltip("Ligado = os vídeos tocam o som que trazem. Desligado = vídeos mudos")]
   public bool somVideos = false;
   [Range(0f, 1f)] public float volumeVideos = 0.8f;
   [Tooltip("Opcional: som ao abrir o ecrã (por exemplo Som_Bip)")]
   public AudioClip somAbrir;
   [Tooltip("Opcional: som ao mudar de página")]
   public AudioClip somPagina;

   [Header("Aspeto")]
   public Color corTitulo = new Color(1f, 0.55f, 0.1f);    // laranja, a cor do olho do ANJOCA-01
   public Color corTeclas = new Color(1f, 0.75f, 0.35f);   // o que está entre parênteses retos
   public Color corFundo = new Color(0.02f, 0.03f, 0.04f, 0.93f);

   [Header("Jogador")]
   [Tooltip("Scripts do Player (e dos filhos) desligados enquanto o ecrã está aberto, procurados pelo nome")]
   public string[] scriptsDesligar = { "PlayerMovement", "Weapon", "TrocaArma", "SuitAbilities", "LanternaPlayer", "DispositivoHack", "DebugHUD", "HUDDetecao" };
   [Tooltip("Opcional: objetos escondidos enquanto o ecrã está aberto (por exemplo o Canvas do minimapa)")]
   public GameObject[] esconder;

   [Header("Estado (ver durante o Play)")]
   public bool aberto = false;
   public int paginaAtual = 0;

   // ---------- Uma só instância ----------

   private static EcraDemonstracao instancia;

   // o ecrã da cena; se não houver nenhum, cria um
   public static EcraDemonstracao Instancia
   {
      get
      {
         if (instancia == null) instancia = FindFirstObjectByType<EcraDemonstracao>();
         if (instancia == null) instancia = new GameObject("EcraDemonstracao").AddComponent<EcraDemonstracao>();
         return instancia;
      }
   }

   // ---------- Estado ----------

   private readonly Queue<ZonaDemonstracao> fila = new Queue<ZonaDemonstracao>();
   private readonly HashSet<string> idsMostrados = new HashSet<string>();
   private readonly List<Behaviour> desligados = new List<Behaviour>();
   private readonly List<GameObject> escondidos = new List<GameObject>();
   private ZonaDemonstracao atual;
   private float escalaTempoAntes = 1f;
   private float abertoDesde;
   private int frameAberto;

   // ---------- Ecrã ----------

   // um elemento da página: a moldura com a imagem ou o vídeo, o leitor de vídeo e o texto por baixo.
   // Há duas: a primeira ocupa o ecrã todo quando a página só tem um elemento; com dois, ficam lado a lado
   private class Coluna
   {
      public GameObject moldura;
      public RawImage imagem;
      public AspectRatioFitter ajuste;
      public VideoPlayer leitor;
      public RenderTexture textura;
      public AudioSource som;
      public TextMeshProUGUI texto;
   }

   private GameObject ecra;
   private TextMeshProUGUI textoTitulo, textoTitulo2, textoRodape;
   private Coluna[] colunas;
   private AudioSource fonteUI;

   private void Awake()
   {
      if (instancia == null) instancia = this;
      else if (instancia != this)
      {
         Debug.LogWarning(name + ": já há um EcraDemonstracao na cena (" + instancia.name + "). Este fica desligado");
         enabled = false;
      }
   }

   private void OnDestroy()
   {
      // se a cena fechar com o ecrã aberto, o jogo não fica parado
      if (aberto) Retomar();
      if (colunas != null)
         foreach (Coluna c in colunas)
            if (c.textura != null) { c.textura.Release(); Destroy(c.textura); }
      if (instancia == this) instancia = null;
   }

   // chamada pela zona. Devolve false se outra zona com este Id já mostrou o ecrã
   public bool MarcarId(string id)
   {
      return idsMostrados.Add(id);
   }

   // chamada pela zona: mostra já, ou depois de fechar o ecrã que está aberto
   public void Mostrar(ZonaDemonstracao zona)
   {
      if (zona == null) return;
      fila.Enqueue(zona);
      if (!aberto) AbrirSeguinte();
   }

   private void Update()
   {
      if (!aberto || atual == null) return;

      Keyboard kb = Keyboard.current;
      if (kb == null) return;

      // no frame em que abre, e durante o tempo mínimo, as teclas não contam
      if (Time.frameCount == frameAberto || Time.unscaledTime - abertoDesde < tempoMinimo) return;

      int total = atual.paginas.Length;
      if (kb[teclaSeguinte].wasPressedThisFrame)
      {
         if (paginaAtual < total - 1) MudarPagina(paginaAtual + 1);
      }
      else if (kb[teclaAnterior].wasPressedThisFrame)
      {
         if (paginaAtual > 0) MudarPagina(paginaAtual - 1);
      }
      else if (kb[teclaContinuar].wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame)
      {
         if (paginaAtual < total - 1) MudarPagina(paginaAtual + 1);
         else Fechar();
      }
   }

   // ---------- Abrir e fechar ----------

   private void AbrirSeguinte()
   {
      // salta zonas que entretanto foram apagadas ou ficaram sem páginas
      atual = null;
      while (fila.Count > 0 && atual == null)
      {
         ZonaDemonstracao z = fila.Dequeue();
         if (z != null && z.paginas != null && z.paginas.Length > 0) atual = z;
      }
      if (atual == null) return;

      if (ecra == null) CriarEcra();

      if (!aberto) Pausar();
      aberto = true;
      abertoDesde = Time.unscaledTime;
      frameAberto = Time.frameCount;

      ecra.SetActive(true);
      paginaAtual = 0;
      MostrarPagina();
      Tocar(somAbrir);
   }

   private void Fechar()
   {
      PararVideos();

      // há outra zona à espera: abre-a já, sem voltar a pôr o jogo a andar
      if (fila.Count > 0)
      {
         AbrirSeguinte();
         if (atual != null) return;
      }

      atual = null;
      ecra.SetActive(false);
      Retomar();
   }

   private void Pausar()
   {
      escalaTempoAntes = Time.timeScale > 0f ? Time.timeScale : 1f;
      Time.timeScale = 0f;
      AudioListener.pause = true;

      // scripts do jogador
      desligados.Clear();
      PlayerStats jogador = FindFirstObjectByType<PlayerStats>();
      if (jogador != null)
      {
         List<string> nomes = new List<string>(scriptsDesligar);
         foreach (Behaviour b in jogador.GetComponentsInChildren<Behaviour>(true))
         {
            if (b == null || !b.enabled) continue;
            if (!nomes.Contains(b.GetType().Name)) continue;
            b.enabled = false;
            desligados.Add(b);
         }
      }

      // objetos a esconder
      escondidos.Clear();
      if (esconder != null)
      {
         foreach (GameObject obj in esconder)
         {
            if (obj == null || !obj.activeSelf) continue;
            obj.SetActive(false);
            escondidos.Add(obj);
         }
      }
   }

   private void Retomar()
   {
      Time.timeScale = escalaTempoAntes;
      AudioListener.pause = false;

      foreach (Behaviour b in desligados)
         if (b != null) b.enabled = true;
      desligados.Clear();

      foreach (GameObject obj in escondidos)
         if (obj != null) obj.SetActive(true);
      escondidos.Clear();

      aberto = false;
   }

   // ---------- Páginas ----------

   private void MudarPagina(int nova)
   {
      paginaAtual = nova;
      MostrarPagina();
      Tocar(somPagina);
   }

   private void MostrarPagina()
   {
      PaginaDemonstracao p = atual.paginas[paginaAtual];
      int total = atual.paginas.Length;

      textoTitulo.text = Maiusculas(p.titulo);

      string rodape = total > 1 ? (paginaAtual + 1) + " / " + total + "          [Setas] Mudar de página          " : "";
      rodape += paginaAtual < total - 1 ? "[Enter] Continuar" : "[Enter] Fechar";
      textoRodape.text = RealcarTeclas(rodape);

      PararVideos();

      if (!p.TemSegundo)
      {
         // um elemento: ocupa o ecrã todo, como sempre
         bool media = MostrarElemento(colunas[0], p.texto, p.imagem, p.video, somVideos);
         DisporColuna(colunas[0], media, 0f, 1120f, 1250f, 30f);
         colunas[1].moldura.SetActive(false);
         colunas[1].texto.gameObject.SetActive(false);
         DisporTitulos(false, 0f, 0f);
         return;
      }

      // dois elementos lado a lado. O som (se ligado) é só o do vídeo da esquerda, para não tocarem os dois
      bool media1 = MostrarElemento(colunas[0], p.texto, p.imagem, p.video, somVideos);
      bool media2 = MostrarElemento(colunas[1], p.texto2, p.imagem2, p.video2, false);

      // largura do ecrã medida em unidades do Canvas (a altura é sempre 1080): as colunas encolhem num ecrã mais estreito
      float larguraEcra = Screen.height > 0 ? 1080f * Screen.width / Screen.height : 1920f;
      float largura = Mathf.Min(880f, (larguraEcra - 120f) / 2f);
      float x = largura / 2f + 20f;
      // sem Texto 2 (por exemplo dois vídeos da mesma coisa), o Texto fica um só, a meio, por baixo dos dois
      bool textoUnico = string.IsNullOrEmpty(p.texto2);
      DisporColuna(colunas[0], textoUnico ? (media1 || media2) : media1, -x, largura, largura, 28f);
      DisporColuna(colunas[1], media2, x, largura, largura, 28f);
      if (textoUnico)
      {
         colunas[1].texto.gameObject.SetActive(false);
         RectTransform rt = colunas[0].texto.rectTransform;
         rt.anchoredPosition = new Vector2(0f, rt.anchoredPosition.y);
         rt.sizeDelta = new Vector2(Mathf.Min(1250f, largura * 2f + 40f), rt.sizeDelta.y);
         colunas[0].texto.fontSize = 30f;
      }

      // com Titulo 2, cada título fica por cima do seu lado; sem ele, o Titulo fica a meio, por cima dos dois
      bool doisTitulos = !string.IsNullOrEmpty(p.titulo2);
      textoTitulo2.text = Maiusculas(p.titulo2);
      DisporTitulos(doisTitulos, x, largura);
   }

   // um título a meio do ecrã (como sempre) ou dois, um por cima de cada lado
   private void DisporTitulos(bool dois, float x, float largura)
   {
      RectTransform r1 = textoTitulo.rectTransform;
      textoTitulo2.gameObject.SetActive(dois);
      if (!dois)
      {
         r1.anchoredPosition = new Vector2(0f, 445f);
         r1.sizeDelta = new Vector2(1400f, 80f);
         textoTitulo.fontSize = 46f;
         return;
      }

      r1.anchoredPosition = new Vector2(-x, 425f);
      r1.sizeDelta = new Vector2(largura, 70f);
      textoTitulo.fontSize = 40f;
      RectTransform r2 = textoTitulo2.rectTransform;
      r2.anchoredPosition = new Vector2(x, 425f);
      r2.sizeDelta = new Vector2(largura, 70f);
      textoTitulo2.fontSize = 40f;
   }

   private static string Maiusculas(string texto)
   {
      return string.IsNullOrEmpty(texto) ? "" : texto.ToUpper();
   }

   // mete o texto e a imagem ou o vídeo (o vídeo ganha se os dois estiverem preenchidos) numa coluna.
   // Devolve true se a coluna tem imagem ou vídeo
   private bool MostrarElemento(Coluna c, string texto, Texture imagem, VideoClip video, bool comSom)
   {
      c.texto.gameObject.SetActive(true);
      c.texto.text = RealcarTeclas(texto);

      bool temVideo = video != null;
      bool temImagem = !temVideo && imagem != null;
      c.moldura.SetActive(temVideo || temImagem);

      if (temVideo)
      {
         AjustarTexturaVideo(c, video);
         LimparTexturaVideo(c.textura);
         c.imagem.texture = c.textura;
         c.ajuste.aspectRatio = video.height > 0 ? (float)video.width / video.height : 16f / 9f;
         PrepararSom(c, comSom);
         c.leitor.clip = video;
         c.leitor.Play();
      }
      else if (temImagem)
      {
         c.imagem.texture = imagem;
         c.ajuste.aspectRatio = imagem.height > 0 ? (float)imagem.width / imagem.height : 16f / 9f;
      }
      return temVideo || temImagem;
   }

   // posição e tamanho de uma coluna. Com imagem ou vídeo, a moldura (16:9) fica em cima e o texto por baixo;
   // sem nada, o texto sobe para o meio do ecrã
   private void DisporColuna(Coluna c, bool temMedia, float x, float larguraMedia, float larguraTexto, float tamanhoLetra)
   {
      const float topo = 375f;        // a moldura começa logo abaixo do título
      const float fundoTexto = -420f; // o texto acaba antes do rodapé
      float alturaMedia = larguraMedia * 9f / 16f;

      RectTransform rm = c.moldura.GetComponent<RectTransform>();
      rm.sizeDelta = new Vector2(larguraMedia, alturaMedia);
      rm.anchoredPosition = new Vector2(x, topo - alturaMedia / 2f);

      RectTransform rt = c.texto.rectTransform;
      c.texto.fontSize = tamanhoLetra;
      if (temMedia)
      {
         float cimaTexto = topo - alturaMedia - 15f;
         rt.sizeDelta = new Vector2(larguraTexto, cimaTexto - fundoTexto);
         rt.anchoredPosition = new Vector2(x, (cimaTexto + fundoTexto) / 2f);
      }
      else
      {
         rt.sizeDelta = new Vector2(larguraTexto, 500f);
         rt.anchoredPosition = new Vector2(x, 40f);
      }
   }

   // [E], [Shift], [Botão esquerdo]... ficam a negrito e noutra cor
   private string RealcarTeclas(string texto)
   {
      if (string.IsNullOrEmpty(texto)) return "";
      string cor = ColorUtility.ToHtmlStringRGB(corTeclas);
      return Regex.Replace(texto, @"\[[^\]]+\]", m => "<color=#" + cor + "><b>" + m.Value + "</b></color>");
   }

   // ---------- Vídeo e som ----------

   private void PararVideos()
   {
      if (colunas == null) return;
      foreach (Coluna c in colunas) c.leitor.Stop();
   }

   private void PrepararSom(Coluna c, bool comSom)
   {
      if (comSom)
      {
         c.leitor.audioOutputMode = VideoAudioOutputMode.AudioSource;
         c.leitor.controlledAudioTrackCount = 1;
         c.leitor.EnableAudioTrack(0, true);
         c.leitor.SetTargetAudioSource(0, c.som);
         c.som.volume = volumeVideos;
      }
      else
      {
         c.leitor.audioOutputMode = VideoAudioOutputMode.None;
      }
   }

   // a textura do vídeo fica com a resolução do próprio vídeo: cada vídeo pode ter a sua,
   // sem ficar esticado nem perder qualidade (a moldura é que o encaixa no ecrã, com barras pretas se for preciso)
   private void AjustarTexturaVideo(Coluna c, VideoClip clip)
   {
      int largura = clip.width > 0 ? (int)clip.width : 1280;
      int altura = clip.height > 0 ? (int)clip.height : 720;
      if (c.textura != null && c.textura.width == largura && c.textura.height == altura) return;

      if (c.textura != null) { c.textura.Release(); Destroy(c.textura); }
      c.textura = new RenderTexture(largura, altura, 0);
      c.textura.name = "Demonstracao_Video_" + c.leitor.name;
      c.leitor.targetTexture = c.textura;
   }

   // pinta a textura de preto, para não aparecer o último frame do vídeo anterior enquanto o novo carrega
   private void LimparTexturaVideo(RenderTexture textura)
   {
      RenderTexture antes = RenderTexture.active;
      RenderTexture.active = textura;
      GL.Clear(true, true, Color.black);
      RenderTexture.active = antes;
   }

   private void Tocar(AudioClip som)
   {
      if (som != null && fonteUI != null) fonteUI.PlayOneShot(som);
   }

   // ---------- Criar o ecrã ----------

   private void CriarEcra()
   {
      ecra = new GameObject("Demonstracao_Ecra", typeof(RectTransform));
      ecra.transform.SetParent(transform, false);
      Canvas canvas = ecra.AddComponent<Canvas>();
      canvas.renderMode = RenderMode.ScreenSpaceOverlay;
      canvas.sortingOrder = 100;   // por cima do minimapa, do dispositivo (20) e da fechadura (25)
      CanvasScaler escala = ecra.AddComponent<CanvasScaler>();
      escala.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
      escala.referenceResolution = new Vector2(1920f, 1080f);
      // segue só a altura: o ecrã cabe sempre de cima a baixo, mesmo numa janela larga e baixa (Free Aspect)
      escala.matchWidthOrHeight = 1f;

      // fundo escuro a tapar o ecrã todo
      GameObject fundoObj = new GameObject("Fundo", typeof(RectTransform), typeof(Image));
      fundoObj.transform.SetParent(ecra.transform, false);
      Image fundo = fundoObj.GetComponent<Image>();
      fundo.color = corFundo;
      fundo.raycastTarget = false;
      RectTransform rf = fundo.rectTransform;
      rf.anchorMin = Vector2.zero;
      rf.anchorMax = Vector2.one;
      rf.offsetMin = Vector2.zero;
      rf.offsetMax = Vector2.zero;

      textoTitulo = CriarTexto("Titulo", new Vector2(0f, 445f), new Vector2(1400f, 80f), 46f);
      textoTitulo.color = corTitulo;
      textoTitulo.fontStyle = FontStyles.Bold;
      // título do segundo elemento (só aparece com Titulo 2 preenchido)
      textoTitulo2 = CriarTexto("Titulo_2", new Vector2(0f, 425f), new Vector2(880f, 70f), 40f);
      textoTitulo2.color = corTitulo;
      textoTitulo2.fontStyle = FontStyles.Bold;
      textoTitulo2.gameObject.SetActive(false);

      colunas = new Coluna[] { CriarColuna(1), CriarColuna(2) };

      textoRodape = CriarTexto("Rodape", new Vector2(0f, -480f), new Vector2(1400f, 50f), 22f);
      textoRodape.color = new Color(0.7f, 0.72f, 0.75f);

      // som de abrir e de mudar de página, a tocar com o som do jogo em pausa
      fonteUI = gameObject.AddComponent<AudioSource>();
      fonteUI.playOnAwake = false;
      fonteUI.spatialBlend = 0f;
      fonteUI.ignoreListenerPause = true;

      ecra.SetActive(false);
   }

   // uma coluna: moldura 16:9 (a imagem ajusta-se lá dentro sem se deformar), texto, leitor de vídeo e som.
   // A posição e o tamanho são acertados em cada página (DisporColuna)
   private Coluna CriarColuna(int numero)
   {
      Coluna c = new Coluna();

      c.moldura = new GameObject("Moldura_" + numero, typeof(RectTransform), typeof(Image));
      c.moldura.transform.SetParent(ecra.transform, false);
      Image fundoMoldura = c.moldura.GetComponent<Image>();
      fundoMoldura.color = Color.black;
      fundoMoldura.raycastTarget = false;
      RectTransform rm = fundoMoldura.rectTransform;
      rm.anchorMin = rm.anchorMax = rm.pivot = new Vector2(0.5f, 0.5f);
      rm.anchoredPosition = new Vector2(0f, 60f);
      rm.sizeDelta = new Vector2(1120f, 630f);

      GameObject mediaObj = new GameObject("Media", typeof(RectTransform), typeof(RawImage));
      mediaObj.transform.SetParent(c.moldura.transform, false);
      c.imagem = mediaObj.GetComponent<RawImage>();
      c.imagem.raycastTarget = false;
      c.ajuste = mediaObj.AddComponent<AspectRatioFitter>();
      c.ajuste.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
      c.ajuste.aspectRatio = 16f / 9f;

      c.texto = CriarTexto("Texto_" + numero, new Vector2(0f, -340f), new Vector2(1250f, 160f), 30f);

      // leitor de vídeo num filho próprio: desenha numa textura que aparece na RawImage.
      // A textura é criada com a resolução de cada vídeo (AjustarTexturaVideo)
      GameObject objLeitor = new GameObject("Leitor_" + numero);
      objLeitor.transform.SetParent(transform, false);
      c.leitor = objLeitor.AddComponent<VideoPlayer>();
      c.leitor.playOnAwake = false;
      c.leitor.isLooping = true;
      c.leitor.renderMode = VideoRenderMode.RenderTexture;
      c.leitor.aspectRatio = VideoAspectRatio.Stretch;   // a textura tem sempre o tamanho do vídeo, por isso não deforma
      c.leitor.timeUpdateMode = VideoTimeUpdateMode.UnscaledGameTime;   // continua a andar com o jogo parado
      c.leitor.skipOnDrop = true;

      // som do vídeo, a tocar com o som do jogo em pausa
      c.som = objLeitor.AddComponent<AudioSource>();
      c.som.playOnAwake = false;
      c.som.spatialBlend = 0f;
      c.som.ignoreListenerPause = true;

      return c;
   }

   private TextMeshProUGUI CriarTexto(string nome, Vector2 posicao, Vector2 tamanho, float tamanhoLetra)
   {
      GameObject obj = new GameObject(nome, typeof(RectTransform));
      obj.transform.SetParent(ecra.transform, false);
      TextMeshProUGUI t = obj.AddComponent<TextMeshProUGUI>();
      RectTransform r = t.rectTransform;
      r.anchorMin = r.anchorMax = r.pivot = new Vector2(0.5f, 0.5f);
      r.anchoredPosition = posicao;
      r.sizeDelta = tamanho;
      t.fontSize = tamanhoLetra;
      t.alignment = TextAlignmentOptions.Center;
      t.color = Color.white;
      t.raycastTarget = false;
      t.richText = true;
      return t;
   }
}
