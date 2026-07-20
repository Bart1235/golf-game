using UnityEngine;

// 1. ｦﾛｰﾊｨｾｧb｡GｽTｫOｱｾ､Wｦｹｸ}･ｻｪｺｪｫ･@ｩwｦｳ Rigidbody｡AｨSｦｳｪｺｸﾜ Unity ｷ|ｦﾛｰﾊｸﾉ､W
[RequireComponent(typeof(Rigidbody))]
public class GolfBallPhysicsTest : MonoBehaviour
{
    private Rigidbody rb;

    // ｡iｧUｱﾐﾀu､ﾆｶｵ｡GｪｬｺAﾂ遙j･ﾎｨﾓｰOｿｲyｬOｧ_･ｿｦbｭｸｦ譯Aｨｾ､鉸yｦbｪﾅ､､ｮﾉ､Sｭｫｽﾆｱｵｦｬﾀｻｲyｫﾊ･]
    private bool isBallFlying = false;

    // 2. Unity ､ｺｫﾘｯｫｩ_ｨ遖｡｡Gｷ昤}･ｻｳQｱｾ､Wｪｫ･Aｩﾎｦb Inspector ﾂIﾀｻ Reset ｮﾉｷ|ｦﾛｰﾊｰ・
    // ﾅｧAｦA､]､｣･ﾎ､箍ﾊ･hｭｱｪOｽﾕｾ罸霰魏ﾑｼﾆ｡I
    void Reset()
    {
        rb = GetComponent<Rigidbody>();
        if (rb != null)
        {
            rb.drag = 3.0f; // ｦﾛｰﾊﾂ・wｪﾅｮ､O｡Aｱｱｨ鋓uｰﾊｶZﾂ・
            rb.angularDrag = 2.0f; // ｦﾛｰﾊﾂ・wｱﾛﾂ爼､O
            rb.collisionDetectionMode = CollisionDetectionMode.Continuous; // ｦﾛｰﾊﾂ・wｳsﾄｻｴ奛Aｹｩｳｨｾｬ・a｡I
            Debug.Log($"<color=cyan>｡iｪｫｲzｨｾｧb｡j､wｦﾛｰﾊｬｰ {gameObject.name} ｳ]ｩwｳﾌｨﾎ Rigidbody ｰﾑｼﾆ｡I</color>");
        }
    }

    void Awake()
    {
        // 3. ｦbｹCﾀｸｰ讙ｺｦﾊｸU､ﾀ､ｧ､@ｬ悅Aｦﾛｰﾊｧ・孖ﾛ､vｨｭ､Wｪｺｭ霰鬘Aｧｹ･､｣ｻﾝｭn･ﾎｷﾆｹｫ､箍ﾊｩ・ｲｸjｩw
        rb = GetComponent<Rigidbody>();

        if (rb != null)
        {
            rb.drag = 3.0f;
            rb.angularDrag = 2.0f;
        }
    }

    void Start()
    {
        // ｫOｫ・ｻｪｺ Start｡]ｭY Awake ､wｸgｧ・・Aｳoｸﾌｷ愑@ﾂｫｫOﾀI｡^
        if (rb == null) rb = GetComponent<Rigidbody>();
    }

    void Update()
    {
        // ｡iｪｬｺAﾂ・ﾛｰﾊｸﾑｰ｣ｾ釭j
        // ｦpｪGｲyｳQｧPｩw･ｿｦbｭｸｦ譯Aｦｭ霰鬪ｺｹBｰﾊｳtｫﾗ､wｸg､pｩ・0.05f｡]ｴX･GﾀR､釭^｡AｴNｦﾛｰﾊｸﾑﾂ・
        if (isBallFlying && rb != null && !rb.isKinematic)
        {
            if (rb.velocity.magnitude < 0.05f)
            {
                isBallFlying = false;
                Debug.Log("｡iｪｫｲzｳqｪｾ｡jｰｪｺｸ､ﾒｲy､wｧｹ･ﾀR､釭Aｸﾑﾂ・qｰT｡A･i･Hｶiｦ讀U､@ｦｸｴｧｱ・I");
            }
        }
    }

    public void ExecuteHit(float speed, float angle)
    {
        // ｡iｧUｱﾐﾀu､ﾆｶｵ｡GﾄdｺIﾀﾋｬd｡jｦpｪGｲyﾁﾙｦbｭｸ｡AｪｽｱｵｸX､｣ｰ譯AｹFｦｨ｡uｵoｧｹ､@ｭﾓｫﾊ･]ｰｱ､銧ｻｴ奛vｪｺｮﾄｪG｡I
        if (isBallFlying)
        {
            Debug.LogWarning("｡iｳqｰTﾂ・w｡jｲyﾁﾙｦbｭｸｦ讖ﾎｫe､@ｱ・ｼｵｲｧAｩｿｲ､･ｻｦｸﾀｻｲyｸ・ﾆ｡C");
            return;
        }

        //Debug.Log($"｡iｪｫｲzｮﾖ､ﾟ｡jｦｨ･\ｱｵｦｬﾀｻｲyｸ・ﾆ｡I､OｹD: {speed}, ｨ､ｫﾗ: {angle}");

        // ｱﾒｰﾊｳqｰTﾂ遙Aﾂ・wﾀｻｲy
        isBallFlying = true;

        // ｡iｬﾛｮeｪｩ｡GｭｫｸmｲyｪｺｳtｫﾗｻPｪｫｲzｪｬｺA｡j
        // ｱN linearVelocity ｧ・ｰｶﾇｲﾎｪｺ velocity｡Aｧｹｬ・ﾑｨMｪｩ･ｻｽﾄｬI
        rb.isKinematic = false;
        transform.localScale = Vector3.one; // ｭｫｸmｲyｪｺﾅ鯀n｡]ｨｾ､鉎e､@ｱ・iｬ}ﾅﾜ､pｫ皖Sｦｳｫ・_｡^
        rb.velocity = Vector3.zero;
        rb.angularVelocity = Vector3.zero;

        // ､Tｨ､ｨ郛ﾆ､ｽｦ｡ﾂ犇ｫ
        float radian = angle * Mathf.Deg2Rad;

        // ､OｹDｽﾕｾ罩Yｼﾆ｡]･ﾘｫe､wｷLｽﾕｦﾜｳﾌｧｹｬ・ｺ 0.1f｡^
        float forceForward = speed * Mathf.Cos(radian) * 0.05f;
        float forceUp = speed * Mathf.Sin(radian) * 0.05f;

        // ｡iｺ・ﾇ､隕V｡j
        // X ｶbｬｰ -forceForward｡]ｩｹ･ｪｫeｶi｡^
        // Y ｶbｬｰ forceUp｡]ｩｹ､Wｭｸ｡^
        // Z ｶbｬｰ 0f
        Vector3 finalForce = new Vector3(-forceForward, forceUp, 0f);

        // ｨﾏ･ﾎ Impulse ﾀｶ｡､OｹDｧ箚yｺ・ﾇﾅF･X･h｡I
        rb.AddForce(finalForce, ForceMode.Impulse);
    }

    // ｡iｧUｱﾐﾀu､ﾆｶｵ｡Gｶiｬ}ｰｰｸﾋｻPｧPｩw｡jｷ擎ｪｺｸ､ﾒｲyｺuｶiｭ隍~ｳ]ｩwｦn Is Trigger ｪｺ Hole ｰﾏｰ・ﾉ｡AUnity ｷ|ｦﾛｰﾊﾄｲｵoｳoｬq
    void OnTriggerEnter(Collider other)
    {
        // ｧPｽﾍｼｲｨ・ｺｪｫ･WｦrｬO､｣ｬO･s "Hole"
        if (other.gameObject.name == "Hole")
        {
            //Debug.Log("｡iｶiｬ}ｧPｩw｡jｰｪｺｸ､ﾒｲy､wｦｨ･\ｺu､Jｲyｬ}ｽdｳI");

            // 1. ｲﾗｷ･ｸﾑｪk｡Gｪｽｱｵｶ}ｱﾒ Kinematic ﾂ・wｪｬｺA｡A､｣ｦA､箍ﾊｰﾊｨ・tｫﾗ｡AｫOﾃﾒ 0 ﾄｵｧi
            if (rb != null)
            {
                rb.isKinematic = true;
            }

            // 2. ｵｱｰｰｸﾋ｡GｱNｲyｪｺｦ・mｲｾｨ・Hole ｪｫ･ｺ､､､ﾟ｡Aｨﾃｩｹｦaｭｱ､UｨI 0.05 ､ｽ､ﾘｼﾒﾀﾀｱｼｶiｬ}ｸﾌｪｺｷPﾄｱ
            Vector3 holePos = other.transform.position;
            transform.position = new Vector3(holePos.x, holePos.y - 0.05f, holePos.z);

            // 3. ｵｱｰｰｸﾋ｡GｱNｲyｵ･､ﾒﾁY､p｡Aｼﾒﾀﾀｲyｱｼｶiｲ`ｳBｮﾉｪｺｻｷｪｱｷP
            transform.localScale = Vector3.one * 0.4f;

            // ﾀｻｲyｦｨ･\ｫ癸AｦPｮﾉｧ箋qｰTﾂ・ﾑｶ}｡Aﾅｪｱｮa･i･Hｴ弴ﾕ､U､@ｲy
            isBallFlying = false;
        }
    }
}