using UnityEngine;
using UnityEngine.InputSystem;

// Torre de vigia (do José). Sobe-se e desce-se pela escada de mão, a andar, sem teletransporte.
// Vai no objeto Torre_Vigia (a raiz do prefab), com o Box Collider Is Trigger que cobre a escada.
// Usa os Degraus e a Plataforma que a torre já tem: não muda nada nos modelos.
//
//   Em baixo: chega-te à escada, olha para ela e carrega no W para te agarrares.
//   Na escada: W sobe, S desce, devagar e sem gravidade. O rato continua a olhar.
//   Lá em cima: continua no W e passas para a plataforma.
//   Para descer: na plataforma, anda para o lado da escada (o lado sem parapeito). Agarras-te sozinho
//   em vez de caíres. Depois, S para descer. Ao tocar no chão, largas a escada.
// O Espaço já não faz nada na torre: volta a ser só o salto.
// Enquanto estás na escada, o PlayerMovement não anda, não salta e não cai (PlayerMovement.NaEscada).
// A torre pode estar rodada: as contas são feitas a partir da posição dos degraus.
public class Torre_Vigia : MonoBehaviour
{
    [SerializeField] GameObject player;

    [Header("Escada")]
    [Tooltip("Metros por segundo a subir e a descer.")]
    public float velocidadeSubir = 2.5f;
    [Tooltip("Metros por segundo a encostar-se à escada ou a passar para a plataforma.")]
    public float velocidadeEncostar = 3f;
    [Tooltip("Até quantos metros da escada te podes agarrar, lá em baixo.")]
    public float distanciaAgarrar = 0.6f;
    [Tooltip("Se ficar vazio, procura o filho \"Degraus\".")]
    public Transform degraus;
    [Tooltip("Se ficar vazio, procura o filho \"Plataforma\".")]
    public Collider plataforma;

    protected bool playerInRange = false;

    CharacterController controller;
    PlayerMovement movimento;

    bool naEscada = false;
    bool aSair = false;          // lá em cima, a passar da escada para a plataforma
    bool ignorarW = false;       // agarrou-se lá em cima com o W premido: o W só conta depois de o largar
    float podeAgarrarEm = 0f;    // depois de largar, espera um bocadinho antes de se poder agarrar outra vez

    // contas da escada, em metros a partir do centro da torre, na horizontal
    bool escadaPronta = false;
    Vector3 fora;                // direção do centro da torre para a escada (o lado sem parapeito)
    Vector3 lado;                // direção ao longo dos degraus
    float centroLado;            // onde fica o meio dos degraus ao longo de "lado"
    float frenteDegraus;         // até onde vão os degraus, para fora
    float bordaPlataforma;       // até onde vai a plataforma, para fora
    float topoPlataforma;        // altura (Y no mundo) do chão da plataforma

    const float folgaTopo = 0.15f;   // lá em cima, os pés param este bocado acima da plataforma (mais do que a pele do Character Controller)

    void Start()
    {
        if (player == null) player = GameObject.FindGameObjectWithTag("Player");
        if (player != null)
        {
            controller = player.GetComponent<CharacterController>();
            movimento = player.GetComponent<PlayerMovement>();
        }
        if (controller == null || movimento == null)
            Debug.LogWarning(name + ": o Player precisa do Character Controller e do PlayerMovement para usar a escada");

        if (degraus == null) degraus = transform.Find("Degraus");
        if (plataforma == null)
        {
            Transform t = transform.Find("Plataforma");
            if (t != null) plataforma = t.GetComponent<Collider>();
        }

        escadaPronta = CalcularEscada(degraus, plataforma);
        if (!escadaPronta)
            Debug.LogWarning(name + ": não encontrei os Degraus (com Box Collider) ou a Plataforma (com Collider)");
    }

    void Update()
    {
        if (!escadaPronta || controller == null || movimento == null) return;

        // morto (PlayerQueda) ou com os controlos desligados (dispositivo de hack): larga a escada e não faz nada
        if (!controller.enabled || !movimento.enabled)
        {
            if (naEscada) Largar();
            return;
        }

        // outro script largou a escada por nós (por exemplo, o respawn em ReporAoRenascer)
        if (naEscada && !movimento.NaEscada)
        {
            naEscada = false;
            aSair = false;
        }

        Keyboard kb = Keyboard.current;
        if (kb == null) return;

        if (!naEscada)
        {
            if (playerInRange && Time.time >= podeAgarrarEm && QuerAgarrar(kb))
                Agarrar(kb);
            return;
        }

        MoverNaEscada(kb);
    }

    // --- Agarrar ---

    bool QuerAgarrar(Keyboard kb)
    {
        float s = Distancia(player.transform.position);
        float pes = PesY();

        // lá em cima: na plataforma (ou a saltar dela), a andar para o lado da escada
        if (pes > topoPlataforma - 0.3f)
        {
            if (pes > topoPlataforma + 0.6f) return false;
            Vector3 v = controller.velocity;
            v.y = 0f;
            return s > bordaPlataforma - controller.radius && Vector3.Dot(v, fora) > 0.5f;
        }

        // em baixo: perto da escada, a olhar para ela, com o W (abaixado não se agarra)
        if (!kb.wKey.isPressed || movimento.Abaixado) return false;
        if (s > LinhaEscada() + distanciaAgarrar) return false;
        Vector3 olhar = player.transform.forward;
        olhar.y = 0f;
        return Vector3.Dot(olhar.normalized, -fora) > 0.5f;
    }

    void Agarrar(Keyboard kb)
    {
        naEscada = true;
        aSair = false;
        // se se agarrou lá em cima a andar com o W, o W ainda não sobe (senão voltava logo para a plataforma)
        ignorarW = PesY() > topoPlataforma - 0.3f && kb.wKey.isPressed;
        movimento.NaEscada = true;
    }

    void Largar()
    {
        naEscada = false;
        aSair = false;
        movimento.NaEscada = false;
        podeAgarrarEm = Time.time + 0.5f;
    }

    // --- Na escada ---

    void MoverNaEscada(Keyboard kb)
    {
        if (ignorarW && !kb.wKey.isPressed) ignorarW = false;

        float vertical = 0f;
        if (kb.wKey.isPressed && !ignorarW) vertical += 1f;
        if (kb.sKey.isPressed) vertical -= 1f;

        float pes = PesY();
        float topo = topoPlataforma + folgaTopo;

        // lá em cima, o W passa-o para a plataforma. O S, a meio caminho, volta para a escada
        if (!aSair && vertical > 0f && pes >= topo - 0.01f) aSair = true;
        if (aSair && vertical < 0f) aSair = false;

        Vector3 posicao = player.transform.position;
        Vector3 alvo = PontoNaHorizontal(aSair ? bordaPlataforma - controller.radius - 0.2f : LinhaEscada(), posicao.y);
        Vector3 falta = alvo - posicao;
        falta.y = 0f;

        // se por alguma razão ficou longe da escada (empurrado, por exemplo), larga.
        // Ao agarrar-se lá em cima, num canto da plataforma, ainda está a uns 1,6 m da escada
        if (falta.magnitude > 3f)
        {
            Largar();
            return;
        }

        Vector3 mover = Vector3.ClampMagnitude(falta, velocidadeEncostar * Time.deltaTime);
        if (!aSair)
        {
            float dy = vertical * velocidadeSubir * Time.deltaTime;
            if (pes + dy > topo) dy = Mathf.Max(0f, topo - pes);   // não passa da plataforma
            mover.y = dy;
        }

        CollisionFlags toques = controller.Move(mover);

        // chegou à plataforma: o PlayerMovement volta a mandar
        if (aSair && falta.magnitude <= 0.05f)
        {
            Largar();
            return;
        }

        // em baixo, a descer, tocou no chão. Só conta encostado à escada e longe da plataforma,
        // para não largar logo ao sair da plataforma (os pés ainda tocam nela)
        if (vertical < 0f && (toques & CollisionFlags.Below) != 0
            && falta.magnitude < 0.1f && pes < topoPlataforma - 0.5f)
            Largar();
    }

    // --- Contas ---

    // Lê os degraus e a plataforma. Devolve false se faltar alguma coisa.
    bool CalcularEscada(Transform osDegraus, Collider aPlataforma)
    {
        if (osDegraus == null || aPlataforma == null) return false;
        BoxCollider[] caixas = osDegraus.GetComponentsInChildren<BoxCollider>();
        if (caixas.Length == 0) return false;

        // o lado da escada é o lado dos degraus, visto do centro da torre
        Vector3 meio = Vector3.zero;
        foreach (BoxCollider c in caixas) meio += c.transform.TransformPoint(c.center);
        meio /= caixas.Length;
        fora = meio - transform.position;
        fora.y = 0f;
        if (fora.sqrMagnitude < 0.0001f) return false;
        fora.Normalize();
        lado = Vector3.Cross(Vector3.up, fora);
        centroLado = Vector3.Dot(meio - transform.position, lado);

        frenteDegraus = float.MinValue;
        foreach (BoxCollider c in caixas)
            frenteDegraus = Mathf.Max(frenteDegraus, MaisLonge(c));

        BoxCollider caixaPlataforma = aPlataforma as BoxCollider;
        bordaPlataforma = caixaPlataforma != null ? MaisLonge(caixaPlataforma) : frenteDegraus;
        topoPlataforma = aPlataforma.bounds.max.y;
        return true;
    }

    // Até onde um Box Collider vai, para o lado da escada (pelos 8 cantos, porque a torre pode estar rodada)
    float MaisLonge(BoxCollider c)
    {
        float maximo = float.MinValue;
        for (int i = 0; i < 8; i++)
        {
            Vector3 canto = new Vector3((i & 1) == 0 ? -0.5f : 0.5f, (i & 2) == 0 ? -0.5f : 0.5f, (i & 4) == 0 ? -0.5f : 0.5f);
            Vector3 mundo = c.transform.TransformPoint(c.center + Vector3.Scale(canto, c.size));
            maximo = Mathf.Max(maximo, Distancia(mundo));
        }
        return maximo;
    }

    // Onde fica o centro do jogador quando está na escada: encostado aos degraus e fora da plataforma,
    // com a folga da pele do Character Controller
    float LinhaEscada()
    {
        float raio = controller != null ? controller.radius + controller.skinWidth : 0.6f;
        return Mathf.Max(frenteDegraus, bordaPlataforma) + raio + 0.05f;
    }

    // Distância de um ponto ao centro da torre, para o lado da escada (na horizontal)
    float Distancia(Vector3 ponto)
    {
        Vector3 d = ponto - transform.position;
        d.y = 0f;
        return Vector3.Dot(d, fora);
    }

    // Ponto à distância s do centro da torre, para o lado da escada, a meio dos degraus, à altura y
    Vector3 PontoNaHorizontal(float s, float y)
    {
        Vector3 p = transform.position + fora * s + lado * centroLado;
        p.y = y;
        return p;
    }

    // Altura dos pés do jogador (Y no mundo)
    float PesY()
    {
        Vector3 centro = player.transform.TransformPoint(controller.center);
        return centro.y - controller.height * 0.5f * player.transform.lossyScale.y;
    }

    private void OnTriggerEnter(Collider other)
    {
        if (other.CompareTag("Player"))
            playerInRange = true;
    }

    private void OnTriggerExit(Collider other)
    {
        if (other.CompareTag("Player"))
            playerInRange = false;
    }

    // Com a torre selecionada, desenha a linha onde o jogador fica na escada (verde) e o ponto onde passa para a plataforma (amarelo)
    private void OnDrawGizmosSelected()
    {
        // fora do Play, sem mexer nos campos (para não criar alterações no prefab)
        Transform d = degraus != null ? degraus : transform.Find("Degraus");
        Collider p = plataforma;
        if (p == null)
        {
            Transform t = transform.Find("Plataforma");
            if (t != null) p = t.GetComponent<Collider>();
        }
        if (!CalcularEscada(d, p)) return;

        Gizmos.color = Color.green;
        Gizmos.DrawLine(PontoNaHorizontal(LinhaEscada(), transform.position.y), PontoNaHorizontal(LinhaEscada(), topoPlataforma + folgaTopo));
        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(PontoNaHorizontal(bordaPlataforma - 0.7f, topoPlataforma + 1f), 0.5f);
    }
}
