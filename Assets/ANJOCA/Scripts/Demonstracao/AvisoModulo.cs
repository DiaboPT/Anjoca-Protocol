using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Mensagem no ecrã quando uma zona (ZonaDemonstracao) desbloqueia módulos:
// "MÓDULO DESBLOQUEADO" e, por baixo, "[2] Blindagem". Não pára o jogo.
// Se a zona der vários de uma vez, aparece uma só mensagem, "MÓDULOS DESBLOQUEADOS",
// com todos na mesma linha ("[2] Blindagem   [3] Precisão   [4] Visor térmico"). A caixa alarga para caberem.
//
// Se o ecrã de demonstração abrir ao mesmo tempo, a mensagem espera que ele feche:
// só começa com o jogo a andar e conta com o tempo do jogo, que está parado enquanto o ecrã está aberto.
// Mensagens de zonas diferentes aparecem uma depois da outra.
//
// Se não o puseres na cena, a primeira zona que desbloquear um módulo cria-o sozinha, com os valores por defeito.
// Põe-no à mão (num objeto vazio chamado "AvisoModulo") só se quiseres mudar os textos, o tempo, a posição, as cores ou o som.
// A mensagem é criada por este script: não é preciso montar nada no Canvas.
// Guia: explicacoes/Zonas_Demonstracao.md
public class AvisoModulo : MonoBehaviour
{
   [Header("Texto")]
   [Tooltip("Título com um módulo")]
   public string titulo = "MÓDULO DESBLOQUEADO";
   [Tooltip("Título com vários módulos de uma vez")]
   public string tituloVarios = "MÓDULOS DESBLOQUEADOS";

   [Header("Tempo")]
   [Tooltip("Segundos que cada mensagem fica no ecrã")]
   public float duracao = 3f;
   [Tooltip("Segundos a aparecer e a desaparecer")]
   public float transicao = 0.3f;

   [Header("Aspeto")]
   [Tooltip("Distância ao topo do ecrã, medida num ecrã de 1920x1080")]
   public float distanciaTopo = 160f;
   [Tooltip("Largura mínima da caixa. Alarga sozinha se o texto não couber")]
   public float larguraMinima = 560f;
   public Color corTitulo = new Color(1f, 0.55f, 0.1f);    // a mesma laranja do ecrã de demonstração
   public Color corTeclas = new Color(1f, 0.75f, 0.35f);
   public Color corFundo = new Color(0.02f, 0.03f, 0.04f, 0.85f);

   [Header("Som")]
   [Tooltip("Opcional: som quando a mensagem aparece (por exemplo Som_Bip)")]
   public AudioClip somAviso;
   [Range(0f, 1f)] public float volume = 1f;

   private static AvisoModulo instancia;

   public static AvisoModulo Instancia
   {
      get
      {
         if (instancia == null) instancia = FindFirstObjectByType<AvisoModulo>();
         if (instancia == null) instancia = new GameObject("AvisoModulo").AddComponent<AvisoModulo>();
         return instancia;
      }
   }

   // uma mensagem à espera: o título e a linha dos módulos
   private class Aviso
   {
      public string titulo;
      public string texto;
   }

   private readonly Queue<Aviso> fila = new Queue<Aviso>();
   private bool aMostrar;
   private float tempo;

   private GameObject painel;
   private RectTransform rectPainel;
   private CanvasGroup grupo;
   private TextMeshProUGUI textoTitulo, textoModulo;
   private AudioSource fonte;

   private void Awake()
   {
      if (instancia == null) instancia = this;
      else if (instancia != this)
      {
         Debug.LogWarning(name + ": já há um AvisoModulo na cena (" + instancia.name + "). Este fica desligado");
         enabled = false;
      }
   }

   private void OnDestroy()
   {
      if (instancia == this) instancia = null;
   }

   // Chamado pela ZonaDemonstracao com os módulos que o jogador ainda não tinha (um ou vários)
   public static void MostrarModulos(ModuloDemonstracao modulos)
   {
      AvisoModulo aviso = Instancia;
      List<string> partes = new List<string>();
      if ((modulos & ModuloDemonstracao.Salto) != 0) partes.Add(aviso.Linha("1", "Salto reforçado"));
      if ((modulos & ModuloDemonstracao.Blindagem) != 0) partes.Add(aviso.Linha("2", "Blindagem"));
      if ((modulos & ModuloDemonstracao.Precisao) != 0) partes.Add(aviso.Linha("3", "Precisão"));
      if ((modulos & ModuloDemonstracao.VisorTermico) != 0) partes.Add(aviso.Linha("4", "Visor térmico"));
      if ((modulos & ModuloDemonstracao.Velocidade) != 0) partes.Add(aviso.Linha("5", "Velocidade"));
      if (partes.Count == 0) return;

      aviso.fila.Enqueue(new Aviso
      {
         titulo = partes.Count > 1 ? aviso.tituloVarios : aviso.titulo,
         texto = string.Join("    ", partes.ToArray())
      });
   }

   // "[2] Blindagem", com a tecla na cor das teclas
   private string Linha(string tecla, string nome)
   {
      string cor = ColorUtility.ToHtmlStringRGB(corTeclas);
      return "<color=#" + cor + "><b>[" + tecla + "]</b></color> " + nome;
   }

   private void Update()
   {
      if (!aMostrar)
      {
         // com o jogo parado (ecrã de demonstração aberto), a mensagem seguinte espera
         if (fila.Count == 0 || Time.timeScale <= 0f) return;
         Comecar(fila.Dequeue());
         return;
      }

      // tempo do jogo: parado enquanto o ecrã de demonstração estiver aberto
      tempo += Time.deltaTime;

      float entrar = transicao > 0f ? Mathf.Clamp01(tempo / transicao) : 1f;
      float sair = transicao > 0f ? Mathf.Clamp01((duracao - tempo) / transicao) : 1f;
      grupo.alpha = Mathf.Min(entrar, sair);

      if (tempo >= duracao)
      {
         aMostrar = false;
         painel.SetActive(false);
      }
   }

   private void Comecar(Aviso aviso)
   {
      if (painel == null) CriarPainel();

      textoTitulo.text = aviso.titulo;
      textoTitulo.color = corTitulo;
      textoModulo.text = aviso.texto;
      painel.GetComponent<Image>().color = corFundo;

      // a caixa alarga para caber o texto mais comprido (vários módulos numa linha)
      float largura = Mathf.Max(textoTitulo.GetPreferredValues(aviso.titulo).x,
                                textoModulo.GetPreferredValues(aviso.texto).x) + 60f;
      largura = Mathf.Max(largura, larguraMinima);
      rectPainel.sizeDelta = new Vector2(largura, 110f);
      rectPainel.anchoredPosition = new Vector2(0f, -distanciaTopo);
      textoTitulo.rectTransform.sizeDelta = new Vector2(largura - 20f, 44f);
      textoModulo.rectTransform.sizeDelta = new Vector2(largura - 20f, 44f);

      tempo = 0f;
      grupo.alpha = 0f;
      aMostrar = true;
      painel.SetActive(true);

      if (somAviso != null) fonte.PlayOneShot(somAviso, volume);
   }

   private void CriarPainel()
   {
      // Canvas por baixo do ecrã de demonstração (que está na ordem 100)
      GameObject objCanvas = new GameObject("AvisoModulo_Canvas", typeof(RectTransform));
      objCanvas.transform.SetParent(transform, false);
      Canvas canvas = objCanvas.AddComponent<Canvas>();
      canvas.renderMode = RenderMode.ScreenSpaceOverlay;
      canvas.sortingOrder = 90;
      CanvasScaler escala = objCanvas.AddComponent<CanvasScaler>();
      escala.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
      escala.referenceResolution = new Vector2(1920f, 1080f);
      escala.matchWidthOrHeight = 1f;

      // caixa escura no topo, ao centro
      painel = new GameObject("Painel", typeof(RectTransform));
      painel.transform.SetParent(objCanvas.transform, false);
      Image fundo = painel.AddComponent<Image>();
      fundo.raycastTarget = false;
      rectPainel = painel.GetComponent<RectTransform>();
      rectPainel.anchorMin = rectPainel.anchorMax = rectPainel.pivot = new Vector2(0.5f, 1f);
      rectPainel.sizeDelta = new Vector2(larguraMinima, 110f);
      grupo = painel.AddComponent<CanvasGroup>();
      grupo.blocksRaycasts = false;
      grupo.interactable = false;

      textoTitulo = CriarTexto("Titulo", new Vector2(0f, 22f), 30f);
      textoTitulo.fontStyle = FontStyles.Bold;
      textoModulo = CriarTexto("Modulo", new Vector2(0f, -22f), 28f);

      // som 2D, a tocar mesmo que o som do jogo esteja em pausa
      fonte = gameObject.AddComponent<AudioSource>();
      fonte.playOnAwake = false;
      fonte.spatialBlend = 0f;
      fonte.ignoreListenerPause = true;

      painel.SetActive(false);
   }

   private TextMeshProUGUI CriarTexto(string nome, Vector2 posicao, float tamanhoLetra)
   {
      GameObject obj = new GameObject(nome, typeof(RectTransform));
      obj.transform.SetParent(painel.transform, false);
      TextMeshProUGUI t = obj.AddComponent<TextMeshProUGUI>();
      RectTransform r = t.rectTransform;
      r.anchorMin = r.anchorMax = r.pivot = new Vector2(0.5f, 0.5f);
      r.anchoredPosition = posicao;
      r.sizeDelta = new Vector2(larguraMinima - 20f, 44f);
      t.fontSize = tamanhoLetra;
      t.alignment = TextAlignmentOptions.Center;
      t.color = Color.white;
      t.raycastTarget = false;
      t.richText = true;
      t.textWrappingMode = TextWrappingModes.NoWrap;
      return t;
   }
}
