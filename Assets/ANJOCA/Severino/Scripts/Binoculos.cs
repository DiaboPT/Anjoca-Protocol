using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using UnityEngine.Rendering.HighDefinition;

// Binóculos da torre de vigia (do José). Está no objeto Torre_Vigia › Binoculos › lente, com um Box Collider Is Trigger.
// Ao pé dos binóculos aparece "[E] Usar binóculos". Com E troca-se a câmara do jogador pela câmara dos binóculos
// e o minimapa desaparece. Com E outra vez volta tudo ao normal.
// Enquanto se vê pelos binóculos:
//   rato         roda a vista para os lados e para cima e para baixo (com limites, a partir da direção da câmara no prefab)
//   roda do rato aproxima e afasta (muda o Field of View da câmara dos binóculos)
//   o jogador fica parado: o PlayerMovement desliga-se (não anda, não salta, não roda o corpo)
//   não se troca de arma: o TrocaArma desliga-se (a roda do rato e o Q não mudam a arma)
//   a mira (CrosshairDinamica) desaparece
//   aparece uma barra do lado direito do ecrã com o zoom mínimo (em baixo), o máximo (em cima) e o atual (o traço que sobe e desce).
//   A barra é criada pelo script, num Canvas só dela: não é preciso montar nada.
// Tudo volta como estava ao largar.
// Se o jogador morrer a ver pelos binóculos, a vista volta logo à câmara do jogador (para se ver a queda)
// e os scripts desligados só voltam a ligar-se quando ele renascer.
// O aviso usa o mesmo texto do Canvas que a porta do cartão, a tampa da cave e o quadro elétrico (RedeEletricaTexto).
public class Binoculos : MonoBehaviour
{
    [Tooltip("Se ficar vazio, usa a Main Camera.")]
    public Camera playerCamera;
    public Camera binocularCamera;
    [SerializeField] public GameObject miniMapa;

    [Header("Aviso no ecrã")]
    public Key tecla = Key.E;
    [Tooltip("Texto ao pé dos binóculos, depois de [E].")]
    public string textoUsar = "Usar binóculos";
    [Tooltip("Texto enquanto estás a ver pelos binóculos, depois de [E].")]
    public string textoLargar = "Largar binóculos   |   Rato: olhar   |   Roda: aproximar";
    [Tooltip("Se ficar vazio, procura sozinho o objeto com o nome de baixo.")]
    public TextMeshProUGUI textoAviso;
    public string nomeTextoAviso = "RedeEletricaTexto";

    [Header("Olhar à volta (rato)")]
    [Tooltip("Graus que a vista roda para cada lado, a partir da direção da câmara no prefab. 180 ou mais = volta inteira.")]
    public float limiteLados = 90f;
    [Tooltip("Graus que a vista sobe, a partir da direção da câmara no prefab.")]
    public float limiteCima = 30f;
    [Tooltip("Graus que a vista desce, a partir da direção da câmara no prefab.")]
    public float limiteBaixo = 30f;
    [Tooltip("Sensibilidade do rato com o mesmo campo de visão do jogador. Com mais zoom fica mais lenta, na mesma proporção, para a vista não saltar.")]
    public float sensibilidade = 0.1f;
    [Tooltip("Field of View normal da câmara do jogador (sem zoom). Serve para a sensibilidade e para calcular o aumento da barra (2x, 3x...).")]
    public float fovReferencia = 60f;

    [Header("Aproximar (roda do rato)")]
    [Tooltip("Field of View com o mínimo de zoom. A câmara do jogador tem 60.")]
    public float fovMaximo = 30f;
    [Tooltip("Field of View com o máximo de zoom. Quanto mais baixo, mais aproxima (10 = 6x, 5 = 12x).")]
    public float fovMinimo = 5f;
    [Tooltip("Field of View sempre que se pega nos binóculos.")]
    public float fovInicial = 20f;
    [Tooltip("Quantos graus de Field of View muda cada clique da roda.")]
    public float passoRoda = 3f;
    [Tooltip("Rapidez da transição entre um zoom e o seguinte.")]
    public float rapidezZoom = 10f;

    [Header("Barra do zoom (lado direito do ecrã, em píxeis de um ecrã 1920x1080)")]
    public bool mostrarBarra = true;
    public float alturaBarra = 300f;
    public float larguraBarra = 6f;
    [Tooltip("Distância da barra à borda direita do ecrã.")]
    public float margemDireita = 80f;
    public Color corBarra = new Color(1f, 1f, 1f, 0.25f);
    [Tooltip("A parte da barra até ao zoom atual.")]
    public Color corEnchimento = new Color(1f, 1f, 1f, 0.7f);
    public Color corTexto = Color.white;
    public float tamanhoTexto = 22f;

    [Header("Enquanto se vê (o PlayerMovement, o TrocaArma e a mira são encontrados sozinhos)")]
    [Tooltip("Outros objetos do ecrã a esconder, se quiseres (por exemplo, outro HUD).")]
    public GameObject[] esconderAoUsar;
    [Tooltip("Outros scripts a desligar, se quiseres.")]
    public Behaviour[] desligarAoUsar;

    private bool playerNearby = false;
    private bool usingBinoculars = false;
    private string ultimoTexto = null;   // o que os binóculos escreveram, para só apagar o que é deles

    // jogador (apanhado ao entrar na zona ou, se não, pela tag Player)
    private PlayerMovement movimento;
    private PlayerStats stats;

    // o que se desliga e esconde enquanto se vê, e como estava antes
    private bool listasProntas = false;
    private readonly List<Behaviour> scripts = new List<Behaviour>();
    private readonly List<bool> scriptsLigados = new List<bool>();
    private readonly List<GameObject> objetos = new List<GameObject>();
    private readonly List<bool> objetosLigados = new List<bool>();
    private bool religarAoRenascer = false;   // morreu a ver: os scripts só voltam quando renascer

    // vista dos binóculos
    private float direcaoBase;   // para onde a câmara aponta no prefab (graus, no mundo, à volta do eixo Y)
    private float inclinacaoBase; // quanto a câmara está inclinada no prefab (graus; positivo = para baixo)
    private float rodarLados = 0f;   // graus a partir da direção base (positivo = para a direita)
    private float rodarCima = 0f;    // graus a partir da inclinação base (positivo = para baixo, como no Unity)
    private float fovAlvo;

    // barra do zoom (criada na primeira vez que se pega nos binóculos)
    private GameObject barra;
    private RectTransform enchimento, marcador;
    private TextMeshProUGUI textoAtual, textoMaximo, textoMinimo;

    void Start()
    {
        if (playerCamera == null) playerCamera = Camera.main;
        if (playerCamera == null) Debug.LogWarning(name + ": falta a Player Camera (e não há Main Camera)");

        // direção da câmara no prefab, no mundo: a vista roda a partir daqui (funciona com a torre rodada)
        Vector3 frente = binocularCamera.transform.forward;
        direcaoBase = Mathf.Atan2(frente.x, frente.z) * Mathf.Rad2Deg;
        inclinacaoBase = -Mathf.Asin(Mathf.Clamp(frente.y, -1f, 1f)) * Mathf.Rad2Deg;
        fovAlvo = fovInicial;

        binocularCamera.gameObject.SetActive(false);

        if (textoAviso == null && !string.IsNullOrEmpty(nomeTextoAviso))
        {
            GameObject obj = GameObject.Find(nomeTextoAviso);
            if (obj != null) textoAviso = obj.GetComponent<TextMeshProUGUI>();
            if (textoAviso == null) Debug.LogWarning(name + ": não encontrei o texto \"" + nomeTextoAviso + "\" no Canvas");
        }

        if (movimento == null)
        {
            GameObject jogador = GameObject.FindGameObjectWithTag("Player");
            if (jogador != null) ApanharJogador(jogador);
        }
    }

    void Update()
    {
        // morreu a ver pelos binóculos e já renasceu: os scripts voltam a ligar-se
        if (religarAoRenascer && (stats == null || !stats.isDead))
        {
            religarAoRenascer = false;
            ReligarScripts();
        }

        // morreu a ver pelos binóculos: larga já, para se ver a queda pela câmara do jogador
        if (usingBinoculars && stats != null && stats.isDead)
        {
            Largar(true);
            return;
        }

        if (!playerNearby) return;

        // morto ao pé dos binóculos: sem aviso e sem E
        if (stats != null && stats.isDead)
        {
            Apagar();
            return;
        }

        Keyboard kb = Keyboard.current;
        if (kb != null && kb[tecla].wasPressedThisFrame)
        {
            if (usingBinoculars) Largar(false);
            else Pegar();
        }

        if (usingBinoculars) MexerVista();

        MostrarTexto("[" + tecla + "] " + (usingBinoculars ? textoLargar : textoUsar));
    }

    // --- Pegar e largar ---

    void Pegar()
    {
        usingBinoculars = true;
        PrepararListas();

        // começa sempre direito, com o zoom inicial
        rodarLados = 0f;
        rodarCima = 0f;
        fovAlvo = Mathf.Clamp(fovInicial, fovMinimo, fovMaximo);
        binocularCamera.fieldOfView = fovAlvo;
        AplicarRotacao();
        CopiarDaCamaraJogador();

        if (playerCamera != null) playerCamera.gameObject.SetActive(false);
        binocularCamera.gameObject.SetActive(true);
        if (miniMapa != null) miniMapa.SetActive(false);

        // desliga o movimento e a troca de arma (guarda como estavam)
        for (int i = 0; i < scripts.Count; i++)
        {
            if (scripts[i] == null) continue;
            scriptsLigados[i] = scripts[i].enabled;
            scripts[i].enabled = false;
        }

        // esconde a mira (e o que estiver na lista)
        for (int i = 0; i < objetos.Count; i++)
        {
            if (objetos[i] == null) continue;
            objetosLigados[i] = objetos[i].activeSelf;
            objetos[i].SetActive(false);
        }

        // mostra a barra do zoom
        if (mostrarBarra)
        {
            if (barra == null) CriarBarra();
            barra.SetActive(true);
            AtualizarBarra();
        }
    }

    // morto = true quando o jogador morreu a ver: o PlayerQueda já desligou os controlos,
    // por isso os scripts só voltam a ligar-se quando ele renascer
    void Largar(bool morto)
    {
        usingBinoculars = false;

        if (playerCamera != null) playerCamera.gameObject.SetActive(true);
        binocularCamera.gameObject.SetActive(false);
        if (miniMapa != null) miniMapa.SetActive(true);
        if (barra != null) barra.SetActive(false);

        // a mira volta já (ela própria sabe o que fazer com o jogador morto)
        for (int i = 0; i < objetos.Count; i++)
        {
            if (objetos[i] != null && objetosLigados[i]) objetos[i].SetActive(true);
            objetosLigados[i] = false;
        }

        if (morto) religarAoRenascer = true;
        else ReligarScripts();
    }

    // volta a ligar os scripts que estavam ligados antes de pegar nos binóculos
    void ReligarScripts()
    {
        for (int i = 0; i < scripts.Count; i++)
        {
            if (scripts[i] != null && scriptsLigados[i]) scripts[i].enabled = true;
            scriptsLigados[i] = false;
        }
    }

    // junta, uma vez, o que se desliga e esconde enquanto se vê
    void PrepararListas()
    {
        if (listasProntas) return;
        listasProntas = true;

        if (movimento != null)
        {
            scripts.Add(movimento);
            TrocaArma troca = movimento.GetComponent<TrocaArma>();
            if (troca != null) scripts.Add(troca);
        }
        if (desligarAoUsar != null)
            foreach (Behaviour b in desligarAoUsar)
                if (b != null && !scripts.Contains(b)) scripts.Add(b);
        foreach (Behaviour b in scripts) scriptsLigados.Add(false);

        CrosshairDinamica mira = FindFirstObjectByType<CrosshairDinamica>();
        if (mira != null) objetos.Add(mira.gameObject);
        if (esconderAoUsar != null)
            foreach (GameObject obj in esconderAoUsar)
                if (obj != null && !objetos.Contains(obj)) objetos.Add(obj);
        foreach (GameObject obj in objetos) objetosLigados.Add(false);
    }

    // --- Vista ---

    void MexerVista()
    {
        Mouse rato = Mouse.current;
        if (rato == null) return;

        // aproximar e afastar: a roda para a frente aproxima (FOV mais baixo).
        // Só conta o sentido da roda, porque o valor por clique muda de computador para computador
        float roda = rato.scroll.ReadValue().y;
        if (roda > 0f) fovAlvo -= passoRoda;
        else if (roda < 0f) fovAlvo += passoRoda;
        fovAlvo = Mathf.Clamp(fovAlvo, fovMinimo, fovMaximo);
        binocularCamera.fieldOfView = Mathf.Lerp(binocularCamera.fieldOfView, fovAlvo, rapidezZoom * Time.deltaTime);

        AtualizarBarra();

        // olhar à volta: com mais zoom, o rato fica mais lento na mesma proporção
        float sens = sensibilidade * binocularCamera.fieldOfView / Mathf.Max(1f, fovReferencia);
        Vector2 delta = rato.delta.ReadValue() * sens;

        rodarLados += delta.x;
        if (limiteLados < 180f) rodarLados = Mathf.Clamp(rodarLados, -limiteLados, limiteLados);
        else rodarLados = Mathf.Repeat(rodarLados + 180f, 360f) - 180f;

        rodarCima = Mathf.Clamp(rodarCima - delta.y, -limiteCima, limiteBaixo);

        AplicarRotacao();
    }

    // Roda a câmara dos binóculos: direção e inclinação do prefab mais o que o rato rodou. Nunca fica torta (sem rolar)
    void AplicarRotacao()
    {
        float inclinacao = Mathf.Clamp(inclinacaoBase + rodarCima, -85f, 85f);
        binocularCamera.transform.rotation = Quaternion.Euler(inclinacao, direcaoBase + rodarLados, 0f);
    }

    // A câmara dos binóculos vê o mesmo que a do jogador (como a CamaraHack faz):
    //  - Culling Mask: a do prefab estava em Everything e via a layer Minimapa (os ícones do minimapa, como o quadrado amarelo do objetivo);
    //  - Volume Layer Mask: a do prefab só tinha Default, por isso a luz e o pós-processamento não eram iguais aos do jogador.
    void CopiarDaCamaraJogador()
    {
        if (playerCamera == null) return;
        binocularCamera.cullingMask = playerCamera.cullingMask;

        HDAdditionalCameraData dadosJogador = playerCamera.GetComponent<HDAdditionalCameraData>();
        HDAdditionalCameraData dadosBinoculos = binocularCamera.GetComponent<HDAdditionalCameraData>();
        if (dadosJogador != null && dadosBinoculos != null) dadosBinoculos.volumeLayerMask = dadosJogador.volumeLayerMask;
    }

    // --- Barra do zoom ---

    // Aumento em relação à vista normal do jogador: 2x quer dizer que as coisas parecem duas vezes maiores
    float Aumento(float fov)
    {
        float normal = Mathf.Tan(fovReferencia * 0.5f * Mathf.Deg2Rad);
        float agora = Mathf.Tan(Mathf.Max(0.1f, fov) * 0.5f * Mathf.Deg2Rad);
        return normal / agora;
    }

    string TextoAumento(float fov)
    {
        return Aumento(fov).ToString("0.0") + "x";
    }

    // Põe o traço e o enchimento no zoom atual. Em baixo é o FOV Maximo (menos zoom), em cima o FOV Minimo (mais zoom).
    // Anda o mesmo bocado em cada clique da roda
    void AtualizarBarra()
    {
        if (barra == null || !barra.activeSelf) return;

        float fov = binocularCamera.fieldOfView;
        float t = Mathf.Clamp01(Mathf.InverseLerp(fovMaximo, fovMinimo, fov));
        float y = t * alturaBarra;

        enchimento.sizeDelta = new Vector2(0f, y);
        marcador.anchoredPosition = new Vector2(0f, y);
        textoAtual.text = TextoAumento(fov);
        textoMaximo.text = TextoAumento(fovMinimo);
        textoMinimo.text = TextoAumento(fovMaximo);
    }

    // Cria a barra num Canvas só dela, por cima do resto do HUD
    void CriarBarra()
    {
        barra = new GameObject("Binoculos_Barra_Zoom");
        Canvas canvas = barra.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 50;
        CanvasScaler escala = barra.AddComponent<CanvasScaler>();
        escala.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        escala.referenceResolution = new Vector2(1920f, 1080f);
        escala.matchWidthOrHeight = 0.5f;

        // trilho: a barra toda, ao meio da borda direita
        RectTransform trilho = CriarRetangulo("Trilho", barra.transform, corBarra);
        trilho.anchorMin = trilho.anchorMax = new Vector2(1f, 0.5f);
        trilho.pivot = new Vector2(1f, 0.5f);
        trilho.sizeDelta = new Vector2(larguraBarra, alturaBarra);
        trilho.anchoredPosition = new Vector2(-margemDireita, 0f);

        // enchimento: de baixo até ao zoom atual
        enchimento = CriarRetangulo("Enchimento", trilho, corEnchimento);
        enchimento.anchorMin = new Vector2(0f, 0f);
        enchimento.anchorMax = new Vector2(1f, 0f);
        enchimento.pivot = new Vector2(0.5f, 0f);
        enchimento.anchoredPosition = Vector2.zero;
        enchimento.sizeDelta = Vector2.zero;

        // traços nas pontas (mínimo e máximo)
        RectTransform pontaCima = CriarRetangulo("Ponta_Maximo", trilho, corTexto);
        pontaCima.anchorMin = pontaCima.anchorMax = new Vector2(0.5f, 1f);
        pontaCima.sizeDelta = new Vector2(larguraBarra * 3f, 2f);
        RectTransform pontaBaixo = CriarRetangulo("Ponta_Minimo", trilho, corTexto);
        pontaBaixo.anchorMin = pontaBaixo.anchorMax = new Vector2(0.5f, 0f);
        pontaBaixo.sizeDelta = new Vector2(larguraBarra * 3f, 2f);

        // traço do zoom atual, com o valor à esquerda
        marcador = CriarRetangulo("Atual", trilho, corTexto);
        marcador.anchorMin = marcador.anchorMax = new Vector2(0.5f, 0f);
        marcador.pivot = new Vector2(0.5f, 0.5f);
        marcador.sizeDelta = new Vector2(larguraBarra * 5f, 4f);

        textoAtual = CriarTexto("Texto_Atual", marcador, tamanhoTexto, TextAlignmentOptions.Right);
        RectTransform rt = textoAtual.rectTransform;
        rt.anchorMin = rt.anchorMax = new Vector2(0f, 0.5f);
        rt.pivot = new Vector2(1f, 0.5f);
        rt.anchoredPosition = new Vector2(-10f, 0f);

        // valores do máximo (em cima) e do mínimo (em baixo)
        textoMaximo = CriarTexto("Texto_Maximo", trilho, tamanhoTexto * 0.8f, TextAlignmentOptions.Center);
        rt = textoMaximo.rectTransform;
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 1f);
        rt.pivot = new Vector2(0.5f, 0f);
        rt.anchoredPosition = new Vector2(0f, 8f);

        textoMinimo = CriarTexto("Texto_Minimo", trilho, tamanhoTexto * 0.8f, TextAlignmentOptions.Center);
        rt = textoMinimo.rectTransform;
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0f);
        rt.pivot = new Vector2(0.5f, 1f);
        rt.anchoredPosition = new Vector2(0f, -8f);

        barra.SetActive(false);
    }

    RectTransform CriarRetangulo(string nome, Transform pai, Color cor)
    {
        GameObject obj = new GameObject(nome, typeof(RectTransform));
        obj.transform.SetParent(pai, false);
        Image imagem = obj.AddComponent<Image>();
        imagem.color = cor;
        imagem.raycastTarget = false;
        return obj.GetComponent<RectTransform>();
    }

    TextMeshProUGUI CriarTexto(string nome, Transform pai, float tamanho, TextAlignmentOptions alinhamento)
    {
        GameObject obj = new GameObject(nome, typeof(RectTransform));
        obj.transform.SetParent(pai, false);
        TextMeshProUGUI texto = obj.AddComponent<TextMeshProUGUI>();
        if (textoAviso != null) texto.font = textoAviso.font;   // a mesma letra do aviso
        texto.fontSize = tamanho;
        texto.color = corTexto;
        texto.alignment = alinhamento;
        texto.textWrappingMode = TextWrappingModes.NoWrap;
        texto.raycastTarget = false;
        texto.rectTransform.sizeDelta = new Vector2(120f, tamanho * 1.4f);
        return texto;
    }

    void OnDestroy()
    {
        if (barra != null) Destroy(barra);
    }

    // --- Zona ---

    void ApanharJogador(GameObject jogador)
    {
        movimento = jogador.GetComponentInParent<PlayerMovement>();
        stats = jogador.GetComponentInParent<PlayerStats>();
    }

    private void OnTriggerEnter(Collider other)
    {
        if (other.CompareTag("Player"))
        {
            playerNearby = true;
            if (movimento == null || stats == null) ApanharJogador(other.gameObject);
        }
    }

    private void OnTriggerExit(Collider other)
    {
        if (other.CompareTag("Player"))
        {
            playerNearby = false;
            Apagar();

            // só acontece se ele for mudado de sítio (por exemplo, o respawn), porque a ver pelos binóculos fica parado
            if (usingBinoculars) Largar(stats != null && stats.isDead);
        }
    }

    void MostrarTexto(string texto)
    {
        if (textoAviso == null) return;
        if (textoAviso.text != texto) textoAviso.text = texto;
        ultimoTexto = texto;
    }

    // apaga o aviso, mas só se ainda for o dos binóculos (o texto é partilhado com outros objetos)
    void Apagar()
    {
        if (textoAviso != null && ultimoTexto != null && textoAviso.text == ultimoTexto) textoAviso.text = "";
        ultimoTexto = null;
    }
}
