using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using TMPro;

// Faz o jogador renascer quando morre, em vez de o jogo acabar. Decide por esta ordem:
//
// 1. Na fuga (terminal ativado): no Checkpoint Fuga (o do líder abatido). Os inimigos da fuga
//    voltam todos ao início e a contagem recomeça nos 60 s.
// 2. Morreu dentro de uma ZonaRenascer (fora da base): num ponto dessa zona.
// 3. Morreu dentro da base: no último checkpoint por onde passou. Os inimigos da base que morreram
//    depois de passar esse checkpoint voltam à vida, no posto deles.
// 4. Morreu num sítio sem zona nem checkpoint: na última zona por onde passou (com um aviso na Console).
// Depois de o jogo acabar (vitória ou explosão), já não renasce.
//
// Em cada zona ou checkpoint usa o primeiro ponto seguro. Seguro = sem soldados perto ou a ver,
// fora do alcance dos drones e dos snipers, e longe das minas.
//
// Vai num objeto vazio da cena (GestorRespawn). Só pode haver um.
// Os outros scripts (PlayerStats, terminal, inimigos) perguntam se ele existe: sem ele, tudo funciona como antes.
public class GestorRespawn : MonoBehaviour
{
    public static GestorRespawn Instancia { get; private set; }

    [Header("Jogador (vazio = procura sozinho)")]
    public PlayerStats jogador;

    [Header("Tempos")]
    [Tooltip("Segundos caído no chão, com a mensagem no ecrã, antes de renascer")]
    public float tempoMorto = 3f;
    [Tooltip("Segundos sem levar dano depois de renascer")]
    public float tempoInvulneravel = 2f;
    [Tooltip("Segundos a escurecer e a clarear o ecrã (só com o Ecra Negro ligado)")]
    public float duracaoFade = 0.5f;

    [Header("O que conta como seguro (para escolher o ponto)")]
    [Tooltip("Nunca renasce mais perto do que isto de um soldado vivo")]
    public float distanciaMinimaSoldado = 8f;
    [Tooltip("Nem com um soldado virado para o sítio (no campo de visão dele) e sem paredes pelo meio, até esta distância")]
    public float distanciaVistaSoldado = 20f;
    [Tooltip("Metros somados ao raio de visão de cada drone")]
    public float margemDrone = 5f;
    [Tooltip("Ligado: também foge da vista dos snipers (alcance e varrimento de cada um)")]
    public bool contarSnipers = true;
    [Tooltip("Nunca renasce mais perto do que isto de uma mina")]
    public float distanciaMinas = 4f;

    [Header("Inimigos que voltam à vida")]
    [Tooltip("Objeto com os inimigos da base (os que voltam quando renasces num checkpoint). Vazio = procura o Inimigos_Base")]
    public Transform inimigosBase;
    [Tooltip("Checkpoint onde renasce durante a fuga (o do líder abatido)")]
    public Checkpoint checkpointFuga;

    [Header("HUD (todos opcionais)")]
    [Tooltip("O TextoResultado do Canvas: mostra a mensagem enquanto estás caído")]
    public TextMeshProUGUI textoResultado;
    public string mensagemMorte = "SINAL PERDIDO\nA restabelecer ligação...";
    [Tooltip("Texto pequeno que mostra 'Checkpoint' quando passas um pela primeira vez")]
    public TextMeshProUGUI textoCheckpoint;
    public float tempoTextoCheckpoint = 2.5f;
    [Tooltip("Image preta a ocupar o ecrã todo, com um Canvas Group com Alpha 0")]
    public CanvasGroup ecraNegro;

    [Header("Estado (ver durante o Play)")]
    [SerializeField] private string checkpointAtual = "(nenhum)";
    [Tooltip("A última zona de renascimento por onde o jogador passou")]
    [SerializeField] private string zonaAtual = "(nenhuma)";
    [SerializeField] private int mortes = 0;

    public Checkpoint CheckpointAtual { get; private set; }
    public ZonaRenascer UltimaZona { get; private set; }
    public bool ARenascer { get; private set; }
    public int Mortes => mortes;

    // jogador
    CharacterController cc;
    PlayerQueda queda;
    PlayerMovement movimento;
    TerminalAutodestruicao terminal;
    bool haviaTerminal;

    // zonas de renascimento (fora da base)
    ZonaRenascer[] zonas = new ZonaRenascer[0];
    float proximaZona;
    const float intervaloZona = 0.5f;   // de quanto em quanto tempo vê em que zona está o jogador
    Vector3 sitioMorte;                 // os pés do jogador quando morreu
    ZonaRenascer zonaMorte;             // a zona onde morreu (null = nenhuma)
    Vector3 sitioInicial;               // onde o jogo começou (último recurso)
    float rotacaoInicial;

    // ameaças (só os que estão ligados), atualizadas de vez em quando
    Enemy[] soldados = new Enemy[0];
    EnemyDrone[] drones = new EnemyDrone[0];
    Sniper[] snipers = new Sniper[0];
    Mina[] minas = new Mina[0];

    // todos os inimigos da base, também os desligados (para os voltar à vida)
    Enemy[] soldadosBase = new Enemy[0];
    EnemyDrone[] dronesBase = new EnemyDrone[0];
    AtivarInimigos[] ativadoresFuga = new AtivarInimigos[0];
    Lider[] lideres = new Lider[0];

    int mascaraVista;    // o que tapa a vista (como na PercecaoInimigo: as árvores não tapam)
    Coroutine textoCheckpointAtivo;

    void Awake()
    {
        if (Instancia != null && Instancia != this)
        {
            Debug.LogWarning("Há mais do que um GestorRespawn na cena. Este (" + name + ") fica desligado");
            enabled = false;
            return;
        }
        Instancia = this;

        int vegetacao = LayerMask.NameToLayer("Vegetacao");
        mascaraVista = ~LayerMask.GetMask("Ignore Raycast", "TransparentFX", "UI", "Player", "Enemy",
            "Minimapa", "VolumeMinimapa", "VolumeMira");
        if (vegetacao >= 0) mascaraVista &= ~(1 << vegetacao);
    }

    void OnDestroy()
    {
        if (Instancia == this) Instancia = null;
    }

    void Start()
    {
        if (jogador == null) jogador = FindFirstObjectByType<PlayerStats>();
        if (jogador == null)
        {
            Debug.LogWarning(name + ": não encontrei o PlayerStats. O respawn não funciona");
            enabled = false;
            return;
        }
        cc = jogador.GetComponent<CharacterController>();
        queda = jogador.GetComponent<PlayerQueda>();
        movimento = jogador.GetComponent<PlayerMovement>();

        terminal = FindFirstObjectByType<TerminalAutodestruicao>();
        haviaTerminal = terminal != null;

        // inimigos da base (também os desligados, como os da fuga e os reforços)
        if (inimigosBase == null)
        {
            GameObject g = GameObject.Find("Inimigos_Base");
            if (g != null) inimigosBase = g.transform;
        }
        if (inimigosBase != null)
        {
            soldadosBase = inimigosBase.GetComponentsInChildren<Enemy>(true);
            dronesBase = inimigosBase.GetComponentsInChildren<EnemyDrone>(true);
        }
        else Debug.LogWarning(name + ": não encontrei o Inimigos_Base. Os inimigos da base não voltam à vida");

        // os da fuga: as listas dos AtivarInimigos que ligam na autodestruição
        List<AtivarInimigos> fuga = new List<AtivarInimigos>();
        foreach (AtivarInimigos a in FindObjectsByType<AtivarInimigos>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (a.quando == AtivarInimigos.Quando.Autodestruicao) fuga.Add(a);
        ativadoresFuga = fuga.ToArray();
        lideres = FindObjectsByType<Lider>(FindObjectsInactive.Include, FindObjectsSortMode.None);

        zonas = FindObjectsByType<ZonaRenascer>(FindObjectsSortMode.None);
        if (zonas.Length == 0) Debug.LogWarning(name + ": não há zonas de renascimento na cena. Fora da base renasces onde o jogo começou");

        sitioInicial = PesDoJogador();
        rotacaoInicial = jogador.transform.eulerAngles.y;
        UltimaZona = ZonaEm(jogador.transform.position);
        if (UltimaZona != null) zonaAtual = UltimaZona.nome;
        AtualizarAmeacas();
    }

    // ======================================================================
    //  CHAMADAS DE OUTROS SCRIPTS
    // ======================================================================

    // chamado pelo PlayerStats quando o jogador morre. Devolve true se ele vai renascer
    public bool JogadorMorreu()
    {
        if (!enabled || jogador == null) return false;
        if (ARenascer) return true;
        if (JogoAcabou()) return false;

        mortes++;
        // onde morreu, antes de mudar alguma coisa
        sitioMorte = PesDoJogador();
        zonaMorte = ZonaEm(jogador.transform.position);
        StartCoroutine(Renascer());
        return true;
    }

    // chamado por um Checkpoint quando o jogador passa por ele
    public void DefinirCheckpoint(Checkpoint cp, bool primeiraVez)
    {
        if (cp == null || ARenascer) return;
        CheckpointAtual = cp;
        checkpointAtual = cp.nome;

        if (primeiraVez)
        {
            Debug.Log("Checkpoint: " + cp.nome);
            if (textoCheckpoint != null)
            {
                if (textoCheckpointAtivo != null) StopCoroutine(textoCheckpointAtivo);
                textoCheckpointAtivo = StartCoroutine(MostrarCheckpoint(cp.nome));
            }
        }
    }

    // ======================================================================
    //  RENASCER
    // ======================================================================

    IEnumerator Renascer()
    {
        ARenascer = true;
        if (textoResultado != null) textoResultado.text = mensagemMorte;

        // fica uns segundos caído; o ecrã escurece no fim
        yield return new WaitForSeconds(Mathf.Max(0f, tempoMorto - duracaoFade));
        yield return StartCoroutine(Fade(1f));

        bool fuga = terminal != null && terminal.Ativado && !terminal.Terminado;

        // onde renasce: na fuga, no checkpoint do líder; senão, na zona onde morreu;
        // senão (morreu dentro da base), no último checkpoint; senão, na última zona por onde passou
        Checkpoint cp = null;
        ZonaRenascer zona = null;
        if (fuga) cp = checkpointFuga != null ? checkpointFuga : CheckpointAtual;
        if (cp == null) zona = zonaMorte;
        if (cp == null && zona == null) cp = CheckpointAtual;
        if (cp == null && zona == null)
        {
            zona = UltimaZona;
            Debug.LogWarning("Morreste fora de todas as zonas de renascimento, em " + sitioMorte.ToString("F1") +
                (zona != null ? ". Renasces na última zona por onde passaste (" + zona.nome + ")" : ". Renasces onde o jogo começou"));
        }

        // checkpoint (dentro da base ou na fuga): os inimigos voltam a estar como quando passaste o checkpoint
        if (cp != null) ReporInimigos(cp, fuga);

        // todos os inimigos esquecem o jogador (os drones voltam ao raio normal antes de escolher o sítio)
        EsquecerTodos();

        Vector3 pes;
        float rotY;
        EscolherSitio(cp, zona, out pes, out rotY);

        // muda o jogador de sítio. O Character Controller liga-se primeiro onde ele morreu e só depois muda:
        // assim as zonas onde estava (portas, estações, ZonaAlerta, terminal...) recebem a saída,
        // como se ele tivesse saído a andar, e as do sítio novo recebem a entrada
        if (cc != null) cc.enabled = true;
        yield return new WaitForFixedUpdate();
        jogador.transform.SetPositionAndRotation(pes + Vector3.up * AlturaDoCentro(), Quaternion.Euler(0f, rotY, 0f));
        Physics.SyncTransforms();
        yield return new WaitForFixedUpdate();

        // outra vez: algum pode ter voltado a ver o corpo enquanto mudava de sítio
        EsquecerTodos();

        // de pé, com a vida cheia
        jogador.Renascer(tempoInvulneravel);
        if (queda != null) queda.Levantar();
        if (movimento != null) movimento.ReporAoRenascer();

        // na fuga, a contagem volta ao início
        if (fuga) terminal.RecomecarContagem();

        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
        if (textoResultado != null && textoResultado.text == mensagemMorte) textoResultado.text = "";

        yield return StartCoroutine(Fade(0f));
        ARenascer = false;
    }

    // o jogo já acabou (ganhou, ou a explosão apanhou-o): já não se renasce
    bool JogoAcabou()
    {
        if (!haviaTerminal) return false;
        return terminal == null || terminal.Terminado;   // o terminal é apagado quando explode
    }

    void EscolherSitio(Checkpoint cp, ZonaRenascer zona, out Vector3 pes, out float rotY)
    {
        Transform ponto = null;
        if (cp != null)
        {
            ponto = cp.MelhorPonto(this);
            if (ponto == null) Debug.LogWarning("O checkpoint " + cp.nome + " não tem pontos de renascimento. Renasces onde o jogo começou");
        }
        else if (zona != null)
        {
            ponto = zona.MelhorPonto(this);
            if (ponto == null) Debug.LogWarning("A zona " + zona.nome + " não tem pontos de renascimento. Renasces onde o jogo começou");
        }

        if (ponto != null)
        {
            pes = ponto.position;
            rotY = ponto.eulerAngles.y;
            return;
        }
        pes = sitioInicial;
        rotY = rotacaoInicial;
    }

    // a zona de renascimento onde fica este sítio (a mais pequena, se houver várias); null = nenhuma
    public ZonaRenascer ZonaEm(Vector3 sitio)
    {
        ZonaRenascer melhor = null;
        foreach (ZonaRenascer z in zonas)
        {
            if (z == null || !z.isActiveAndEnabled || !z.Contem(sitio)) continue;
            if (melhor == null || z.Volume < melhor.Volume) melhor = z;
        }
        return melhor;
    }

    // de vez em quando vê em que zona está o jogador: é para onde vai se morrer num buraco do mapa
    void Update()
    {
        if (jogador == null || jogador.isDead || ARenascer) return;
        if (Time.time < proximaZona) return;
        proximaZona = Time.time + intervaloZona;

        ZonaRenascer z = ZonaEm(jogador.transform.position);
        if (z != null && z != UltimaZona)
        {
            UltimaZona = z;
            zonaAtual = z.nome;
        }
    }

    // ======================================================================
    //  INIMIGOS
    // ======================================================================

    void AtualizarAmeacas()
    {
        soldados = FindObjectsByType<Enemy>(FindObjectsSortMode.None);
        drones = FindObjectsByType<EnemyDrone>(FindObjectsSortMode.None);
        snipers = FindObjectsByType<Sniper>(FindObjectsSortMode.None);
        minas = FindObjectsByType<Mina>(FindObjectsSortMode.None);
    }

    void EsquecerTodos()
    {
        AtualizarAmeacas();
        foreach (Enemy e in soldados) if (e != null) e.Esquecer();
        foreach (EnemyDrone d in drones) if (d != null) d.Esquecer();
        // as zonas da trincheira: o alarme acaba e a barra volta a 0
        foreach (DetecaoZona z in DetecaoZona.todas) if (z != null) z.Repor();
    }

    // dentro da base: os que morreram depois de passares o checkpoint voltam à vida no posto,
    // e os vivos que andavam atrás de ti voltam já ao posto. Na fuga, os da fuga voltam todos ao início
    void ReporInimigos(Checkpoint cp, bool fuga)
    {
        float desde = cp.MomentoAtivacao;

        foreach (Enemy e in soldadosBase)
        {
            if (e == null) continue;
            if (e.Morto)
            {
                if (e.MomentoMorte > desde) e.Reviver();
            }
            else if (e.gameObject.activeInHierarchy && e.estado != EstadoInimigo.Calmo)
            {
                e.VoltarAoPosto();
            }
        }
        foreach (EnemyDrone d in dronesBase)
        {
            if (d == null) continue;
            if (d.Morto)
            {
                if (d.MomentoMorte > desde) d.Reviver();
            }
            else if (d.gameObject.activeInHierarchy && d.playerInVisionRadius)
            {
                d.VoltarAoPosto();
            }
        }

        // reforços do líder: enquanto o líder estiver vivo, voltam sempre a ficar à espera de ser chamados
        // (desligados, no posto e com a vida cheia), mesmo os que morreram antes do checkpoint
        foreach (Lider l in lideres)
        {
            if (l == null || l.reforcos == null) continue;
            Enemy liderEnemy = l.GetComponent<Enemy>();
            if (liderEnemy == null || liderEnemy.Morto) continue;
            l.Repor();
            foreach (Enemy r in l.reforcos)
            {
                if (r == null) continue;
                if (r.Morto) r.Reviver();
                else if (!r.gameObject.activeSelf) continue;   // ainda à espera: fica como está
                r.Esquecer();   // senão voltavam em combate, com o medidor cheio
                r.VoltarAoPosto();
                r.gameObject.SetActive(false);
            }
        }

        if (!fuga) return;

        // fuga: os inimigos da fuga voltam todos, vivos e no posto
        foreach (AtivarInimigos a in ativadoresFuga)
        {
            if (a == null || a.inimigos == null) continue;
            foreach (GameObject go in a.inimigos)
            {
                if (go == null) continue;
                Enemy e = go.GetComponent<Enemy>();
                EnemyDrone d = go.GetComponent<EnemyDrone>();
                if (e != null)
                {
                    if (e.Morto) e.Reviver();
                    else
                    {
                        if (!go.activeSelf) go.SetActive(true);
                        e.VoltarAoPosto();
                    }
                }
                else if (d != null)
                {
                    if (d.Morto) d.Reviver();
                    else
                    {
                        if (!go.activeSelf) go.SetActive(true);
                        d.VoltarAoPosto();
                    }
                }
                else if (!go.activeSelf) go.SetActive(true);
            }
        }
    }

    // ======================================================================
    //  É SEGURO?
    // ======================================================================

    // pes: o sítio no chão onde o jogador vai ficar de pé
    public bool Seguro(Vector3 pes)
    {
        Vector3 cabeca = pes + Vector3.up * 1.6f;

        foreach (Enemy e in soldados)
        {
            if (e == null || !e.isActiveAndEnabled || e.presentHealth <= 0) continue;
            float d = Vector3.Distance(e.transform.position, pes);
            if (d < distanciaMinimaSoldado) return false;
            if (d < distanciaVistaSoldado && NoCampoDeVisao(e, pes))
            {
                Vector3 olhos = e.Percecao != null ? e.Percecao.Olhos() : e.transform.position + Vector3.up * 1.6f;
                if (LinhaLivre(cabeca, olhos, 0.3f)) return false;
            }
        }

        foreach (EnemyDrone dr in drones)
        {
            if (dr == null || !dr.isActiveAndEnabled || dr.presentHealth <= 0) continue;
            if (Vector3.Distance(dr.transform.position, pes) < dr.visionRadius + margemDrone) return false;
        }

        if (contarSnipers)
        {
            foreach (Sniper s in snipers)
            {
                if (s == null || !s.isActiveAndEnabled || s.morto) continue;
                Vector3 paraJogador = cabeca - s.transform.position;
                if (paraJogador.magnitude > s.alcance) continue;
                // o sniper varre para os dois lados: conta o varrimento todo, mais metade do cone
                Vector3 frente = s.transform.forward;
                frente.y = 0f;
                Vector3 plano = paraJogador;
                plano.y = 0f;
                if (Vector3.Angle(frente, plano) > s.anguloVarrimento * 2f + s.anguloVisao * 0.5f) continue;
                if (LinhaLivre(cabeca, s.transform.position, 2f)) return false;
            }
        }

        foreach (Mina m in minas)
        {
            if (m == null) continue;
            if (Vector3.Distance(m.transform.position, pes) < distanciaMinas) return false;
        }

        return true;
    }

    // metros até ao soldado ou drone vivo mais perto (para escolher o ponto menos mau de um checkpoint)
    public float DistanciaAoPerigo(Vector3 pes)
    {
        float menor = float.MaxValue;
        foreach (Enemy e in soldados)
        {
            if (e == null || !e.isActiveAndEnabled || e.presentHealth <= 0) continue;
            menor = Mathf.Min(menor, Vector3.Distance(e.transform.position, pes));
        }
        foreach (EnemyDrone dr in drones)
        {
            if (dr == null || !dr.isActiveAndEnabled || dr.presentHealth <= 0) continue;
            menor = Mathf.Min(menor, Vector3.Distance(dr.transform.position, pes) - dr.visionRadius);
        }
        return menor;
    }

    // o sítio fica dentro do campo de visão do soldado (o ângulo periférico da PercecaoInimigo, 120 graus)?
    static bool NoCampoDeVisao(Enemy e, Vector3 pes)
    {
        float angulo = e.Percecao != null ? e.Percecao.anguloPeriferico : 120f;
        Vector3 frente = e.transform.forward;
        frente.y = 0f;
        Vector3 paraSitio = pes - e.transform.position;
        paraSitio.y = 0f;
        if (paraSitio.sqrMagnitude < 0.01f || frente.sqrMagnitude < 0.01f) return true;
        return Vector3.Angle(frente, paraSitio) <= angulo * 0.5f;
    }

    // há linha de vista da cabeça do jogador até ao inimigo? Uma parede a menos de 'folga' metros
    // do inimigo não conta (é a torre do sniper, por exemplo)
    bool LinhaLivre(Vector3 cabeca, Vector3 inimigo, float folga)
    {
        Vector3 dir = inimigo - cabeca;
        float dist = dir.magnitude;
        if (dist < 0.01f) return true;
        if (!Physics.Raycast(cabeca, dir / dist, out RaycastHit hit, dist, mascaraVista, QueryTriggerInteraction.Ignore))
            return true;
        return dist - hit.distance <= folga;
    }

    // ======================================================================
    //  AJUDAS
    // ======================================================================

    // os pés do jogador (o fundo do Character Controller)
    Vector3 PesDoJogador()
    {
        if (cc == null) return jogador.transform.position + Vector3.down;
        return jogador.transform.position + Vector3.up * (cc.center.y - cc.height / 2f);
    }

    // quanto o centro do Player fica acima dos pés (mais 5 cm, para não nascer enterrado)
    float AlturaDoCentro()
    {
        if (cc == null) return 1.05f;
        return -(cc.center.y - cc.height / 2f) + 0.05f;
    }

    IEnumerator Fade(float alvo)
    {
        if (ecraNegro == null) yield break;
        if (duracaoFade <= 0f)
        {
            ecraNegro.alpha = alvo;
            yield break;
        }
        float inicio = ecraNegro.alpha;
        float t = 0f;
        while (t < duracaoFade)
        {
            t += Time.deltaTime;
            ecraNegro.alpha = Mathf.Lerp(inicio, alvo, t / duracaoFade);
            yield return null;
        }
        ecraNegro.alpha = alvo;
    }

    IEnumerator MostrarCheckpoint(string nome)
    {
        textoCheckpoint.text = "CHECKPOINT\n" + nome;
        yield return new WaitForSeconds(tempoTextoCheckpoint);
        textoCheckpoint.text = "";
    }
}
