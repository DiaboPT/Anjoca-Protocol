using UnityEngine;
using UnityEngine.InputSystem;

// Movimento FPS: WASD andar, Shift correr, Alt esquerdo (segurar) andar devagar, Espaço saltar, Ctrl esquerdo abaixar,
// rato olhar, Esc solta o rato.
// Pôr na Capsule. A Main Camera fica como filha da Capsule.
[RequireComponent(typeof(CharacterController))]
public class PlayerMovement : MonoBehaviour
{
    [Header("Movimento")]
    public float walkSpeed = 5f;
    public float runSpeed = 8f;
    public float jumpHeight = 1.5f;   // salto normal (o reforçado está no SuitAbilities)
    public float gravity = -20f;

    [Header("Descer rampas e escadas")]
    [Tooltip("Até quantos metros abaixo dos pés procura chão para colar o jogador ao descer rampas e escadas. 0 desliga.")]
    public float distanciaColar = 0.5f;

    [Header("Câmara")]
    public Transform cameraTransform; // arrastar a Main Camera
    public float mouseSensitivity = 0.1f;
    
    [Header("Zoom (depois de apanhar o módulo de Precisão)")]
    public float zoomFOV = 30f;     // campo de visão com zoom (o normal é 60)
    public float zoomSpeed = 10f;   // rapidez da transição
    public float zoomSensitivity = 0.05f;   // sensibilidade do rato com zoom total

    [Header("Andar abaixado")]
    public Key teclaAbaixar = Key.LeftCtrl;
    public bool segurarTecla = false;       // desligado: carrega uma vez para baixar e outra para levantar. Ligado: só fica abaixado enquanto a tecla estiver premida
    public float crouchSpeed = 2.5f;        // velocidade abaixado (o Shift não corre abaixado)
    public float alturaAbaixado = 1.2f;     // altura da cápsula abaixado (de pé é a do Character Controller)
    public float rapidezAbaixar = 4f;       // metros por segundo a que a cápsula e a câmara descem e sobem

    // true enquanto está abaixado (ou a meio de baixar). Lido pela sombra e, mais tarde, pela deteção dos snipers
    public bool Abaixado { get; private set; }

    [Header("Andar devagar")]
    public Key teclaDevagar = Key.LeftAlt;  // segurar para andar devagar (passos silenciosos, os soldados dão menos por ti)
    public float slowSpeed = 2f;            // velocidade devagar (de pé andas a 5). Ganha ao Shift e ignora a Velocidade do Fato
    // abaixado e devagar ao mesmo tempo anda à mais lenta das duas (crouchSpeed ou slowSpeed)

    // true enquanto a tecla de andar devagar está premida. Lido pelo RuidoPassosJogador e pela PercecaoInimigo
    public bool Devagar { get; private set; }

    // true enquanto o jogador está agarrado à escada de uma torre de vigia. Quem o liga e desliga,
    // e quem mexe o jogador enquanto está ligado, é o Torre_Vigia. Lido também pelo RuidoPassosJogador
    public bool NaEscada { get; set; }

    /**** DANO DE QUEDA ****/
    [Header("Dano de queda")]
    [Tooltip("Quedas até esta altura (metros) não tiram vida. O salto reforçado sobe 3 m.")]
    public float alturaSemDano = 4f;
    [Tooltip("Vida que tira por cada metro acima da Altura Sem Dano. A blindagem ligada corta metade (no PlayerStats).")]
    public float danoPorMetro = 10f;
    [Tooltip("Sons ao aterrar com dano: toca um ao calhas (Dor_1, Dor_2, Dor_3).")]
    public AudioClip[] sonsDanoQueda;
    [Range(0f, 1f)] public float volumeDanoQueda = 1f;
    [Tooltip("Se ficar vazio, usa o AudioSource do Player, ou cria um.")]
    public AudioSource fonteSomQueda;
    /****************/

    Camera cam;
    float normalFOV;

    CharacterController controller;
    SuitAbilities abilities;
    float verticalVelocity;
    float pitch;

    /**** DANO DE QUEDA ****/
    PlayerStats stats;
    bool noAr;              // true desde que saiu do chão até voltar a tocar nele
    float pontoMaisAlto;    // Y mais alto a que chegou enquanto esteve no ar
    /****************/

    /**** CARLOS ****/
    // --- Coice das armas ---
    // o Weapon chama o AplicarCoice() a cada tiro: a câmara sobe um bocado e desvia-se para um lado,
    // e volta sozinha ao sítio. Fica à parte do pitch do rato, para não estragar a pontaria do jogador
    float coiceCima = 0f;     // graus que o coice tem a câmara levantada
    float coiceLado = 0f;     // graus que a tem desviada para a direita
    float coiceVolta = 8f;    // graus por segundo a voltar ao sítio (quem manda nisto é a arma)
    float coiceEspera = 0f;   // só começa a voltar a partir deste momento
    /****************/

    // valores de pé, guardados no arranque
    float alturaDePe;
    float pes;                  // Y dos pés, em relação ao Player (Center Y − Height ÷ 2)
    Vector3 centroDePe;
    Vector3 cameraDePe;
    float alturaAtual;
    bool pedidoAbaixado;        // no modo de carregar uma vez: o jogador pediu para ficar abaixado

    void Awake()
    {
        controller = GetComponent<CharacterController>();
        abilities = GetComponent<SuitAbilities>();

        /**** DANO DE QUEDA ****/
        stats = GetComponent<PlayerStats>();
        if (fonteSomQueda == null) fonteSomQueda = GetComponent<AudioSource>();
        if (fonteSomQueda == null)
        {
            fonteSomQueda = gameObject.AddComponent<AudioSource>();
            fonteSomQueda.playOnAwake = false;
            fonteSomQueda.spatialBlend = 0f;   // som 2D: é o próprio jogador
        }
        /****************/

        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
        
        if (cameraTransform != null)
        {
            cam = cameraTransform.GetComponent<Camera>();
            if (cam != null) normalFOV = cam.fieldOfView;
            cameraDePe = cameraTransform.localPosition;
        }

        // a altura de pé é a que está no Character Controller
        alturaDePe = controller.height;
        centroDePe = controller.center;
        pes = centroDePe.y - alturaDePe / 2f;
        alturaAtual = alturaDePe;
    }

    /**** CARLOS ****/
    // chamado pelo Weapon em cada tiro.
    //  cima  = graus que a câmara sobe neste tiro
    //  lado  = graus para a direita (negativo = para a esquerda)
    //  maximo = limite do desvio acumulado, para a câmara não fugir para o céu
    //  volta = graus por segundo a recuperar, depois de parares de disparar
    //  espera = segundos parado antes de começar a recuperar
    public void AplicarCoice(float cima, float lado, float maximo, float volta, float espera)
    {
        coiceCima = Mathf.Clamp(coiceCima + cima, -maximo, maximo);
        coiceLado = Mathf.Clamp(coiceLado + lado, -maximo, maximo);
        coiceVolta = volta;
        coiceEspera = Time.time + espera;
    }
    /****************/

    void Update()
    {
        Keyboard kb = Keyboard.current;
        Mouse mouse = Mouse.current;
        if (kb == null || mouse == null) return;

        // --- Olhar ---
        // Passa suavemente de mouseSensitivity para zoomSensitivity à medida que a câmara aproxima
        float sensibilidade = mouseSensitivity;
        if (cam != null)
        {
            float progressoZoom = Mathf.InverseLerp(normalFOV, zoomFOV, cam.fieldOfView); // 0 = normal, 1 = zoom total
            sensibilidade = Mathf.Lerp(mouseSensitivity, zoomSensitivity, progressoZoom);
        }

        Vector2 look = mouse.delta.ReadValue() * sensibilidade;
        transform.Rotate(0f, look.x, 0f);                 // o corpo roda para os lados
        pitch = Mathf.Clamp(pitch - look.y, -85f, 85f);   // a câmara sobe/desce, com limite

        /**** CARLOS ****/
        // o coice do tiro volta ao sítio sozinho, mas só uns instantes depois do último tiro.
        // Sem essa espera, numa rajada a câmara voltava entre um tiro e o seguinte e nunca chegava a subir
        if (Time.time >= coiceEspera)
        {
            float volta = coiceVolta * Time.deltaTime;
            coiceCima = Mathf.MoveTowards(coiceCima, 0f, volta);
            coiceLado = Mathf.MoveTowards(coiceLado, 0f, volta);
        }
        /****************/

        if (cameraTransform != null)
            cameraTransform.localRotation = Quaternion.Euler(Mathf.Clamp(pitch - coiceCima, -89f, 89f), coiceLado, 0f);

        // --- Zoom: botão direito, só depois de apanhar o módulo de Precisão e ativar no módulo na tecla 3 ---
        if (cam != null)
        {
            bool aFazerZoom = abilities != null && abilities.precisionActive && mouse.rightButton.isPressed;
            float fovAlvo = aFazerZoom ? zoomFOV : normalFOV;
            cam.fieldOfView = Mathf.Lerp(cam.fieldOfView, fovAlvo, zoomSpeed * Time.deltaTime);
        }
        
        // --- Abaixar ---
        bool querAbaixado;
        if (segurarTecla)
        {
            querAbaixado = kb[teclaAbaixar].isPressed;
        }
        else
        {
            if (kb[teclaAbaixar].wasPressedThisFrame) pedidoAbaixado = !pedidoAbaixado;
            // abaixado, o Espaço levanta (em vez de saltar)
            if (pedidoAbaixado && kb.spaceKey.wasPressedThisFrame) pedidoAbaixado = false;
            querAbaixado = pedidoAbaixado;
        }
        // quer levantar mas tem um teto por cima: continua abaixado até sair de lá
        Abaixado = querAbaixado || (alturaAtual < alturaDePe - 0.01f && !TemEspacoParaLevantar());
        AtualizarAltura();

        // --- Escada da torre de vigia: quem mexe o jogador é o Torre_Vigia. Aqui não anda, não salta e não cai ---
        if (NaEscada)
        {
            verticalVelocity = 0f;
            noAr = false;   // DANO DE QUEDA: descer a escada não é cair. Se a largar a meio, conta só a partir daí
            return;
        }

        // --- Andar ---
        Vector3 move = Vector3.zero;
        if (kb.wKey.isPressed) move += transform.forward;
        if (kb.sKey.isPressed) move -= transform.forward;
        if (kb.dKey.isPressed) move += transform.right;
        if (kb.aKey.isPressed) move -= transform.right;
        move = Vector3.ClampMagnitude(move, 1f);          // na diagonal não anda mais rápido

        Devagar = kb[teclaDevagar].isPressed;

        float speed = walkSpeed;
        if (Abaixado) speed = crouchSpeed;                 // abaixado não corre
        else if (kb.leftShiftKey.isPressed && !Devagar) speed = runSpeed;   // devagar ganha ao Shift
        // Velocidade do Fato (tecla 5): multiplica o andar e o correr (devagar não)
        if (abilities != null && abilities.speedActive && !Devagar) speed *= abilities.speedMultiplier;
        if (Devagar) speed = Mathf.Min(speed, slowSpeed);

        // --- Saltar e gravidade ---
        bool estavaNoChao = controller.isGrounded;
        bool saltou = false;
        if (estavaNoChao)
        {
            if (verticalVelocity < 0f) verticalVelocity = -2f;   // mantém colado ao chão
            if (kb.spaceKey.wasPressedThisFrame && alturaAtual >= alturaDePe - 0.01f)   // abaixado (ou a levantar) não salta
            {
                verticalVelocity = Mathf.Sqrt(GetJumpHeight() * -2f * gravity);
                saltou = true;
            }
        }
        verticalVelocity += gravity * Time.deltaTime;

        Vector3 velocity = move * speed;
        velocity.y = verticalVelocity;
        float yAntes = transform.position.y;   // DANO DE QUEDA: de onde parte, se sair do chão agora
        controller.Move(velocity * Time.deltaTime);

        // A descer uma rampa, o empurrão de -2 não chega (na escada da cave, a andar, são precisos 3,3 m/s;
        // a correr, 5,3) e o jogador sai do chão e cai aos saltinhos. Se estava no chão, não saltou e ficou
        // no ar, procura chão logo abaixo e cola-o lá.
        if (estavaNoChao && !saltou && !controller.isGrounded)
            ColarAoChao();

        VerificarQueda(yAntes);   // DANO DE QUEDA

        // --- Esc solta o rato (útil no editor) ---
        if (kb.escapeKey.wasPressedThisFrame)
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }
    }

    // Encolhe ou estica a cápsula aos poucos, com os pés sempre no mesmo sítio, e a câmara desce ou sobe o mesmo
    void AtualizarAltura()
    {
        float alturaAlvo = Abaixado ? alturaAbaixado : alturaDePe;
        alturaAtual = Mathf.MoveTowards(alturaAtual, alturaAlvo, rapidezAbaixar * Time.deltaTime);

        controller.height = alturaAtual;
        controller.center = new Vector3(centroDePe.x, pes + alturaAtual / 2f, centroDePe.z);

        if (cameraTransform != null)
        {
            Vector3 posicao = cameraDePe;
            posicao.y -= alturaDePe - alturaAtual;
            cameraTransform.localPosition = posicao;
        }
    }

    // Vê se há espaço por cima da cabeça para pôr-se de pé (ex.: a passagem coberta da trincheira)
    bool TemEspacoParaLevantar()
    {
        float falta = alturaDePe - alturaAtual;
        if (falta <= 0.01f) return true;

        // uma esfera do tamanho da cápsula, a partir do topo da cabeça, sobe o que falta para ficar de pé
        float raio = controller.radius * 0.9f;
        Vector3 topo = transform.TransformPoint(controller.center + Vector3.up * (alturaAtual / 2f - controller.radius));
        RaycastHit[] toques = Physics.SphereCastAll(topo, raio, Vector3.up, falta + 0.05f, ~0, QueryTriggerInteraction.Ignore);

        foreach (RaycastHit toque in toques)
        {
            // ignora o próprio jogador (cápsula, braços, arma)
            if (toque.collider == controller || toque.transform.IsChildOf(transform)) continue;
            return false;
        }
        return true;
    }

    // Lança uma esfera para baixo a partir da base da cápsula. Se houver chão a menos de distanciaColar,
    // desce o jogador até lá. Se não houver (um degrau alto, uma varanda), deixa-o cair como de costume.
    void ColarAoChao()
    {
        if (distanciaColar <= 0f) return;

        float raio = controller.radius * 0.9f;   // um pouco mais pequena, para não começar já a tocar numa parede
        Vector3 centro = transform.TransformPoint(controller.center);
        Vector3 origem = centro + Vector3.down * (controller.height / 2f - controller.radius);
        float distancia = distanciaColar + controller.skinWidth + (controller.radius - raio);

        if (!Physics.SphereCast(origem, raio, Vector3.down, out RaycastHit hit, distancia, ~0, QueryTriggerInteraction.Ignore))
            return;

        // só cola a chão onde se consegue andar, nunca a uma parede inclinada demais
        if (Vector3.Angle(hit.normal, Vector3.up) > controller.slopeLimit) return;

        controller.Move(Vector3.down * hit.distance);   // o Move para ao tocar no chão, por isso não o atravessa
        verticalVelocity = -2f;
    }

    /**** RESPAWN ****/
    // chamado pelo GestorRespawn quando o jogador renasce: olha em frente, sem coice nem queda acumulada
    public void ReporAoRenascer()
    {
        pitch = 0f;
        verticalVelocity = -2f;
        coiceCima = 0f;
        coiceLado = 0f;
        NaEscada = false;   // se morreu agarrado à escada de uma torre de vigia
        noAr = false;       // DANO DE QUEDA: renascer não é cair de onde morreu
    }
    /****************/

    /**** DANO DE QUEDA ****/
    // Chamado no fim de cada Update, depois de mexer o jogador.
    // No ar, guarda o ponto mais alto a que chegou. Ao tocar no chão, a queda é esse ponto menos onde aterrou.
    // Até alturaSemDano não acontece nada; acima disso tira danoPorMetro por cada metro a mais.
    // O dano passa pelo PlayerStats.TakeDamage: com a blindagem ligada fica metade, e logo a seguir a renascer não tira nada.
    void VerificarQueda(float yAntes)
    {
        float y = transform.position.y;

        if (!controller.isGrounded)
        {
            if (!noAr)
            {
                noAr = true;
                pontoMaisAlto = yAntes;   // saiu do chão agora: conta a partir de onde estava
            }
            pontoMaisAlto = Mathf.Max(pontoMaisAlto, y);   // a saltar ainda sobe: conta do topo do salto
            return;
        }

        if (!noAr) return;   // já estava no chão
        noAr = false;

        float queda = pontoMaisAlto - y;
        if (queda <= alturaSemDano || stats == null) return;

        float dano = (queda - alturaSemDano) * danoPorMetro;
        float vidaAntes = stats.health;
        stats.TakeDamage(dano);
        float tirou = vidaAntes - stats.health;

        Debug.Log("Queda de " + queda.ToString("0.0") + " m: tirou " + tirou.ToString("0.#") + " de vida");

        // só faz o som se tirou mesmo vida (logo a seguir a renascer não tira)
        if (tirou > 0f && sonsDanoQueda != null && sonsDanoQueda.Length > 0 && fonteSomQueda != null)
        {
            AudioClip som = sonsDanoQueda[Random.Range(0, sonsDanoQueda.Length)];
            if (som != null) fonteSomQueda.PlayOneShot(som, volumeDanoQueda);
        }
    }
    /****************/

    // Altura do salto: reforçada se o Salto do Fato estiver ligado
    public float GetJumpHeight()
    {
        if (abilities != null && abilities.jumpActive)
            return abilities.boostedJumpHeight;
        return jumpHeight;
    }
}
