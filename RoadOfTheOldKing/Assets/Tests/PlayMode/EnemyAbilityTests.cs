// Ported 18 Nov from the Tools/Verification snippet EnemyAbilityPlayModeChecks.cs.txt, logic unchanged: the test runner gives each
// test an empty Play Mode scene with no GameSession, the setup these checks always needed. Run it from
// Window > General > Test Runner > PlayMode. The body still reads like the snippet; tidy it when this area is next touched.
#if UNITY_EDITOR
using System;
using System.Linq;
using System.Collections.Generic;
using RoadOfTheOldKing.Enemies;
using RoadOfTheOldKing.Player;
using UnityEngine;
using UnityEditor;

public sealed class EnemyAbilityTests
{
    [UnityEngine.TestTools.UnityTest]
    public System.Collections.IEnumerator EnemyAbilities()
    {
        yield return CheckRun.Settle();
        CheckRun.Expect(Run());
    }

    private static object Run()
    {
        // Empty, save-free Play Mode only. Synchronous policy/action/physics regression; no authored scene changes. Scavenger duel section 26 Oct; boar duel 28 Oct; boss bar 28 Oct.
        if (!EditorApplication.isPlaying || UnityEngine.Object.FindFirstObjectByType<RoadOfTheOldKing.Progression.GameSession>() != null || RoadOfTheOldKing.Enemies.EnemyRegistry.Active.Count != 0)
            throw new Exception("Use an empty Play Mode scene without GameSession.");
        var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        var passed = new System.Collections.Generic.List<string>();
        Action<bool,string> check = (ok,label) => { if (!ok) throw new Exception("FAIL: " + label); passed.Add(label); };
        var created = new System.Collections.Generic.List<GameObject>();
        var simulation = Physics2D.simulationMode;
        var random = UnityEngine.Random.state;
        Func<string,Vector2,GameObject> spawn = (path,position) => {
            var obj = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(path), position, Quaternion.identity);
            created.Add(obj);
            foreach (var fx in obj.GetComponentsInChildren<RoadOfTheOldKing.Enemies.EnemyImpactFeedback>()) fx.enabled = false;
            return obj;
        };
        try {
            Physics2D.simulationMode = SimulationMode2D.Script;
            UnityEngine.Random.InitState(163);
            var victim = new GameObject("Ability verification target"); created.Add(victim); victim.SetActive(false);
            var playerBody = victim.AddComponent<Rigidbody2D>(); playerBody.gravityScale = 0; playerBody.constraints = RigidbodyConstraints2D.FreezeRotation;
            victim.AddComponent<CircleCollider2D>().radius = .375f;
            var player = victim.AddComponent<RoadOfTheOldKing.Player.PlayerHealth>(); victim.SetActive(true);
            var root = spawn("Assets/Prefabs/Combat/Wolf.prefab", new Vector2(1000,1000));
            var brain = root.GetComponent<RoadOfTheOldKing.Enemies.PredatorBrain>();
            var brainType = brain.GetType();
            var body = root.GetComponent<Rigidbody2D>();
            var shape = root.GetComponent<Collider2D>();
            var hp = root.GetComponent<RoadOfTheOldKing.Combat.Damageable>();
            var reaction = root.GetComponent<RoadOfTheOldKing.Combat.HitReaction>();
            Action<string,object> set = (name,value) => brainType.GetField(name,flags).SetValue(brain,value);
            var tick = brainType.GetMethod("Tick",flags);
            var begin = brainType.GetMethod("BeginAttack",flags);
            var enter = brainType.GetMethod("Enter",flags);
            set("target",player); brainType.GetMethod("Start",flags).Invoke(brain,null);
            set("lungeWindup",new Vector2(.8f,.8f)); set("feintChance",0f); set("followUpChance",0f); set("retaliateChance",0f); set("counterChance",0f);
            var home = body.position;
            Action<Vector2> move = p => { playerBody.position=p; victim.transform.position=p; playerBody.linearVelocity=Vector2.zero; Physics2D.SyncTransforms(); };
            Action<float> step = dt => { tick.Invoke(brain,new object[]{dt}); if(dt>0) Physics2D.Simulate(dt); };
            Action reset = () => { brain.ResetOnRest(); player.HealAtRest(); player.DebugGodMode=false; set("feintChance",0f);set("followUpChance",0f); Physics2D.SyncTransforms(); };
            Action<bool,bool> attack = (lunge,quick) => { begin.Invoke(brain,new object[]{lunge,Vector2.right,quick,false}); };
            reset(); move(home+Vector2.right*4); attack(true,false);
            check(brain.State==RoadOfTheOldKing.Enemies.PredatorState.Windup && !reaction.Armored,"predator starts with an unarmored windup");
            check(brain.Action.IsRunning&&!brain.Action.Begin(new RoadOfTheOldKing.Enemies.EvadeAction(body,Vector2.left,2,.2f)),"predator attacks and evades share exclusive ownership");
            var predatorView=root.GetComponent<RoadOfTheOldKing.Enemies.PredatorSpriteView>();
            var predatorRender=predatorView.GetType().GetMethod("LateUpdate",flags);
            var predatorGround=root.GetComponent<RoadOfTheOldKing.Enemies.EnemyAttackGround>();var groundRender=predatorGround.GetType().GetMethod("LateUpdate",flags);
            var predatorGroundView=(MeshRenderer)predatorGround.GetType().GetField("view",flags).GetValue(predatorGround);var predatorMark=(Material)predatorGround.GetType().GetField("material",flags).GetValue(predatorGround);
            var predatorSprite=(SpriteRenderer)predatorView.GetType().GetField("bodyVisual",flags).GetValue(predatorView);
            var predatorSet=(RoadOfTheOldKing.Enemies.PredatorAnimationSet)predatorView.GetType().GetField("animations",flags).GetValue(predatorView);
            predatorRender.Invoke(predatorView,null);groundRender.Invoke(predatorGround,null);
            check(predatorGroundView.enabled&&predatorMark.GetFloat("_Lane")==brain.LaneLength&&Mathf.Approximately(predatorMark.GetFloat("_Radius"),brain.LaneWidth*.5f)&&predatorSprite.sprite!=null,"predator windup still renders its authored art and draws its lane on the ground");
            check(predatorSet.walk!=null&&predatorSet.bite!=null&&predatorSet.walkCycleLength==2.4f,"inherited animation data retains original clips and gait tuning");
            step(0);check(brain.StateProgress==0,"zero time preserves the commitment clock");
            float lead=(float)brain.GetType().GetField("lockLead",flags).GetValue(brain);
            move(home+new Vector2(4,1));step(.8f-lead-.02f);var tracked=brain.AttackDirection;
            check(Vector2.Dot(tracked,new Vector2(4,1).normalized)>.999f&&!brain.IsLaneLocked,"lunge tracks during early windup");
            move(home+new Vector2(4,-2));step(.03f);
            check(brain.IsLaneLocked&&brain.AttackDirection==tracked,"lunge locks at its lock lead");
            groundRender.Invoke(predatorGround,null);
            check(predatorMark.GetFloat("_Locked")==1f,"locked lunge retains its dodge cue");
            step(lead-.009f);check(brain.State==RoadOfTheOldKing.Enemies.PredatorState.Lunge&&reaction.Armored,"committed lunge acquires armor");
            hp.DebugReceiveHit(new RoadOfTheOldKing.Combat.CombatHit(victim,RoadOfTheOldKing.Combat.AttackKind.LightChop,1,Vector2.left,0,.2f));
            check(hp.Health==hp.MaxHealth-1&&!reaction.IsStaggered&&brain.State==RoadOfTheOldKing.Enemies.PredatorState.Lunge,"armor permits damage but prevents interruption");
            step(.02f);check(body.linearVelocity.sqrMagnitude>1&&Vector2.Dot(body.linearVelocity.normalized,tracked)>.99f,"lunge moves along the committed lane");
            for(int i=0;i<30&&brain.State==RoadOfTheOldKing.Enemies.PredatorState.Lunge;i++)step(.02f);
            check(brain.State==RoadOfTheOldKing.Enemies.PredatorState.Recover&&!reaction.Armored,"lunge ends in an unarmored punish window");
            step((float)brainType.GetField("lungeRecovery",flags).GetValue(brain)+.01f);check(brain.State==RoadOfTheOldKing.Enemies.PredatorState.Reposition,"recovery returns the wolf to repositioning");
            // Codex, 18 Nov: the lunge's chalk ends where its bite can still land (the leap keeps its tuned damping).
            {var heroShape=player.GetComponent<Collider2D>();
             Func<float,bool> lungeAt=gap=>{reset();float lane=brain.LaneLength;move(home+Vector2.right*(lane+gap));float edge=heroShape.ClosestPoint(home).x-home.x;move(home+Vector2.right*(2f*(lane+gap)-edge));
              int before=player.Health.Health;attack(true,false);for(int i=0;i<150&&brain.Action.IsRunning;i++)step(.02f);return player.Health.Health<before;};
             check(!lungeAt(.05f),"a hero just past the lunge's chalk is safe (chalk "+brain.LaneLength.ToString("0.00")+")");check(lungeAt(-.15f),"a hero just inside the lunge's chalk is bitten");}
            // Codex, 18 Nov: a poise break early in a missed lunge's recovery keeps the opening it owed (less the stagger).
            reset();move(home+Vector2.right*9);attack(true,false);for(int i=0;i<120&&brain.State!=RoadOfTheOldKing.Enemies.PredatorState.Recover;i++)step(.02f);
            step(.06f);hp.DebugReceiveHit(new RoadOfTheOldKing.Combat.CombatHit(victim,RoadOfTheOldKing.Combat.AttackKind.LightChop,30,Vector2.left,0f,.3f));
            step(.3f);reaction.Clear();step(.25f); // the stagger runs on Time.time, which a synchronous check never advances: end it by hand
            check(brain.State==RoadOfTheOldKing.Enemies.PredatorState.Staggered,"a poise break early in its recovery keeps the opening it owed");
            step(.15f);check(brain.State!=RoadOfTheOldKing.Enemies.PredatorState.Staggered,"and it acts again once that opening is spent (owed "+((float)brainType.GetField("owedRecovery",flags).GetValue(brain)).ToString("0.00")+", elapsed "+((float)brainType.GetField("elapsed",flags).GetValue(brain)).ToString("0.00")+", staggered "+reaction.IsStaggered+")");
            // 18 Nov: a snap tracks through its whole windup, so its ground cue stays unlocked until the bite.
            reset();move(home+Vector2.right*.9f);attack(false,true);step(.1f);move(home+new Vector2(.6f,.6f));step(.02f);groundRender.Invoke(predatorGround,null);
            check(brain.State==RoadOfTheOldKing.Enemies.PredatorState.Windup&&Vector2.Dot(brain.AttackDirection,new Vector2(.6f,.6f).normalized)>.99f&&!brain.IsAttackLocked&&predatorMark.GetFloat("_Locked")==0f,"a tracking snap windup doesn't show the locked cue");
            reset();move(home+Vector2.right*.9f);attack(false,true);step(.28f);step(.02f);
            check(player.Health.Health==player.Health.MaxHealth-(int)brainType.GetField("snapDamage",flags).GetValue(brain),"snap delivers authored damage");
            player.HealAtRest();step(.02f);check(player.Health.Health==player.Health.MaxHealth,"snap cannot repeat its contact attempt");
            reset();move(home+Vector2.right*4);attack(false,true);step(.28f);step(.02f);move(home+Vector2.right*.9f);step(.02f);
            check(player.Health.Health==player.Health.MaxHealth,"missed snap does not gain a late hit");
            reset();move(home+Vector2.right*4);set("feintChance",1f);attack(true,false);
            check(brain.IsFeint,"authored feint selection remains available");
            for(int i=0;i<50&&brain.State==RoadOfTheOldKing.Enemies.PredatorState.Windup;i++)step(.02f);
            check(brain.State==RoadOfTheOldKing.Enemies.PredatorState.Reposition&&!reaction.Armored&&player.Health.Health==player.Health.MaxHealth,"feint breaks off without damage");
            reset();move(home+Vector2.right*7);set("followUpChance",1f);attack(true,false);step(.81f);
            for(int i=0;i<30&&brain.State==RoadOfTheOldKing.Enemies.PredatorState.Lunge;i++)step(.02f);
            check(brain.State==RoadOfTheOldKing.Enemies.PredatorState.Windup&&!brain.IsFeint,"miss can chain a quick follow-up");
            check(brain.IsFollowUp,"the follow-up is marked as one");for(int i=0;i<80&&(brain.State==RoadOfTheOldKing.Enemies.PredatorState.Windup||brain.State==RoadOfTheOldKing.Enemies.PredatorState.Lunge);i++)step(.02f);
            check(brain.State!=RoadOfTheOldKing.Enemies.PredatorState.Windup,"a missed follow-up never chains another (18 Nov)");
            reset();move(home+Vector2.right*4);set("evadeDirection",Vector2.left);enter.Invoke(brain,new object[]{RoadOfTheOldKing.Enemies.PredatorState.Evade,.2f});step(.1f);
            check(body.position.x<home.x-.5f&&!reaction.Armored,"evade owns retreat movement without armor");step(.11f);
            check(brain.State==RoadOfTheOldKing.Enemies.PredatorState.Stalk,"evade returns control to the decision policy");
            reset();move(home+Vector2.right*4);attack(true,false);
            hp.DebugReceiveHit(new RoadOfTheOldKing.Combat.CombatHit(victim,RoadOfTheOldKing.Combat.AttackKind.LightChop,30,Vector2.left,3,.3f));
            float impulse=body.linearVelocity.x;
            check(brain.State==RoadOfTheOldKing.Enemies.PredatorState.Staggered&&reaction.IsStaggered&&!reaction.Armored,"actual stagger cancels commitment");
            tick.Invoke(brain,new object[]{.02f});check(impulse<0&&body.linearVelocity.x==impulse,"stagger preserves weapon knockback");
            reset();move(home+Vector2.right*4);attack(true,false);step(.81f);brain.enabled=false;
            check(!reaction.Armored&&body.linearVelocity==Vector2.zero,"disable clears armor and motion");brain.enabled=true;
            check(!brain.Action.IsRunning&&brain.State==RoadOfTheOldKing.Enemies.PredatorState.Idle,"re-enable cannot resume a cancelled predator action");
            reset();body.linearVelocity=Vector2.right*3;brain.enabled=false;check(body.linearVelocity==Vector2.zero,"disable also stops non-action locomotion");brain.enabled=true;
            reset();attack(true,false);hp.DebugReceiveHit(new RoadOfTheOldKing.Combat.CombatHit(victim,RoadOfTheOldKing.Combat.AttackKind.LightChop,999,Vector2.left,3,.3f));
            check(brain.IsDefeated&&!shape.enabled&&!reaction.Armored,"death clears commitment and collision");
            var visit=brain.CaptureVisitState();int version=brain.ResetVersion;brain.ResetOnRest();
            check(!brain.IsDefeated&&shape.enabled&&hp.Health==hp.MaxHealth&&body.position==home&&brain.ResetVersion==version+1,"rest restores health, home and presentation version");
            brain.RestoreVisitState(visit);check(brain.IsDefeated&&!shape.enabled,"visit restoration preserves defeat without replaying combat");
            var boar = spawn("Assets/Prefabs/Combat/MossbackBoar.prefab",new Vector2(1020,1000));
            var pursuit = boar.GetComponent<RoadOfTheOldKing.Enemies.PursuitBrain>();
            var pursuitType=pursuit.GetType();pursuitType.GetField("target",flags).SetValue(pursuit,player);
            var pursuitTick=pursuitType.GetMethod("Tick",flags);
            var boarBody=boar.GetComponent<Rigidbody2D>();var boarHp=boar.GetComponent<RoadOfTheOldKing.Combat.Damageable>();
            var boarReaction=boar.GetComponent<RoadOfTheOldKing.Combat.HitReaction>();var boarShape=boar.GetComponent<Collider2D>();
            var charge=pursuit.Action;var boarHome=boarBody.position;
            var definition=AssetDatabase.LoadAssetAtPath<RoadOfTheOldKing.Enemies.EnemyAttackDefinition>("Assets/Settings/Enemies/MossbackCharge.asset");
            var spec=definition.settings;
            Action resetBoar=()=>{pursuit.ResetOnRest();player.HealAtRest();player.DebugGodMode=false;Physics2D.SyncTransforms();};
            resetBoar();move(boarHome+Vector2.right*5);
            check(pursuit.TryBeginAttack(spec,player,Vector2.right),"charge obtains shared action ownership");
            var competingAction=new RoadOfTheOldKing.Enemies.EvadeAction(boarBody,Vector2.up,2,.2f);
            check(!charge.Begin(competingAction)&&!pursuit.TryBeginAttack(spec,player,Vector2.up)&&competingAction.IsComplete,"busy runner rejects another ability before starting it");
            charge.Tick(0);charge.Tick(float.NaN);charge.Tick(float.PositiveInfinity);
            check(charge.Progress==0&&boarBody.linearVelocity==Vector2.zero,"invalid or paused time cannot advance an action");
            move(boarHome+new Vector2(4,2));charge.Tick(.2f);var lane=charge.Direction;
            check(Vector2.Dot(lane,new Vector2(4,2).normalized)>.999f&&!charge.IsLocked,"charge tracks before cutoff");
            charge.Tick(.21f);move(boarHome+new Vector2(4,-3));charge.Tick(.2f);
            check(charge.IsLocked&&charge.Direction==lane,"charge keeps the locked lane");
            charge.Tick(spec.windup-.61f+.001f);check(charge.Phase==RoadOfTheOldKing.Enemies.EnemyAttackPhase.Active,"charge enters its active window");
            for(int i=0;i<45&&charge.Phase==RoadOfTheOldKing.Enemies.EnemyAttackPhase.Active;i++){charge.Tick(.02f);Physics2D.Simulate(.02f);}
            var travel=Vector2.Distance(boarBody.position,boarHome);
            check(charge.Phase==RoadOfTheOldKing.Enemies.EnemyAttackPhase.Recovery&&travel>6&&travel<=8.01f&&player.Health.Health==player.Health.MaxHealth,"sidestep avoids bounded charge travel");
            check(Mathf.Abs(travel-pursuit.ChargeDistance)<.15f,"the drawn charge ends where an open-ground charge stops (travel "+travel.ToString("0.00")+", drawn "+pursuit.ChargeDistance.ToString("0.00")+", speed x time "+(spec.chargeSpeed*spec.active).ToString("0.00")+", 18 Nov)");
            charge.Tick(spec.recovery-.01f);check(charge.IsRunning&&boarBody.linearVelocity==Vector2.zero,"charge recovery holds movement ownership");
            charge.Tick(.02f);check(!charge.IsRunning,"charge completion releases ownership");
            // 18 Nov (Codex): the charge hurts no farther than its drawn tip. The hero's nearest edge stands just past it, then just inside.
            {var heroShape=player.GetComponent<Collider2D>();float tip=spec.chargeSpeed*spec.active/(1f+Time.fixedDeltaTime*boarBody.linearDamping)+spec.reach;
             Func<float,bool> chargeAt=gap=>{resetBoar();move(boarHome+Vector2.right*(tip+gap));float edge=heroShape.ClosestPoint(boarHome).x-boarHome.x;move(boarHome+Vector2.right*(2f*(tip+gap)-edge));
              int before=player.Health.Health;pursuit.TryBeginAttack(spec,player,Vector2.right);charge.Tick(spec.windup);
              for(int i=0;i<60&&charge.Phase==RoadOfTheOldKing.Enemies.EnemyAttackPhase.Active;i++){charge.Tick(.02f);Physics2D.Simulate(.02f);}
              charge.Cancel();return player.Health.Health<before;};
             check(!chargeAt(.05f),"a hero just past the drawn tip is safe");check(chargeAt(-.15f),"a hero just inside the drawn tip is hit");
             // Codex, 18 Nov: a thin post grazing the boar's shoulder on its final step ends the charge where it stands; the hit
             // must reach from there, not from the step it planned. The post sits clear of the line to the hero.
             float stopAt=tip-spec.reach;resetBoar();boarBody.position=boarHome+Vector2.right*stopAt;boar.transform.position=boarBody.position;Physics2D.SyncTransforms();
             float lateral=.8f*boarShape.bounds.extents.y;Vector2 face=System.Array.Find(Physics2D.RaycastAll(new Vector2(boarShape.bounds.center.x+5f,boarShape.bounds.center.y+lateral),Vector2.left,10f),h=>h.collider==boarShape).point; // its front at shoulder height
             var post=new GameObject("Ability verification graze post");created.Add(post);post.transform.position=new Vector2(face.x+.23f,boarShape.bounds.center.y+lateral); // inside the last step's sweep (.22), beyond the one before
             post.AddComponent<BoxCollider2D>().size=new Vector2(.1f,.1f);resetBoar();Physics2D.SyncTransforms();
             bool safe=!chargeAt(.05f);float stoppedAt=boarBody.position.x-boarHome.x;var sweep=new RaycastHit2D[4];
             bool grazed=boarShape.Cast(Vector2.right,sweep,spec.chargeSpeed*Time.fixedDeltaTime+.02f)>0&&System.Array.Exists(sweep,h=>h.collider!=null&&h.collider.gameObject==post);
             check(grazed&&Mathf.Abs(stoppedAt-stopAt)<.05f,"the post grazes the boar's shoulder on its last step, not before (stopped at "+stoppedAt.ToString("0.00")+")");
             check(safe,"a charge ended by grazing a post on its last step can't hurt past the drawn tip");
             UnityEngine.Object.DestroyImmediate(post);Physics2D.SyncTransforms();}
            resetBoar();move(boarHome+Vector2.right*4);var copy=spec;pursuit.TryBeginAttack(copy,player,Vector2.right);copy.windup=100;charge.Tick(spec.windup);
            check(charge.Phase==RoadOfTheOldKing.Enemies.EnemyAttackPhase.Active&&definition.settings.windup==spec.windup,"commitment snapshots tuning without mutating its asset");
            resetBoar();move(boarHome+Vector2.right*3);pursuit.TryBeginAttack(spec,player,Vector2.right);charge.Tick(spec.windup);
            for(int i=0;i<45&&charge.Phase==RoadOfTheOldKing.Enemies.EnemyAttackPhase.Active;i++){charge.Tick(.02f);Physics2D.Simulate(.02f);}
            check(charge.HasContact&&player.Health.Health==player.Health.MaxHealth-24,"charge delivers one authored contact");
            player.HealAtRest();charge.Tick(.3f);check(player.Health.Health==player.Health.MaxHealth,"charge recovery cannot hit again");
            resetBoar();move(boarHome+Vector2.right);player.DebugGodMode=true;pursuit.TryBeginAttack(spec,player,Vector2.right);charge.Tick(spec.windup);charge.Tick(.02f);
            check(charge.HasContact&&charge.Phase==RoadOfTheOldKing.Enemies.EnemyAttackPhase.Recovery&&player.Health.Health==player.Health.MaxHealth,"protected contact consumes the charge");
            resetBoar();move(boarHome+Vector2.right*4);
            var wall=new GameObject("Ability verification wall");created.Add(wall);wall.transform.position=boarHome+Vector2.right*2;wall.AddComponent<BoxCollider2D>().size=new Vector2(.05f,4);Physics2D.SyncTransforms();
            pursuit.TryBeginAttack(spec,player,Vector2.right);charge.Tick(spec.windup);
            for(int i=0;i<45&&charge.Phase==RoadOfTheOldKing.Enemies.EnemyAttackPhase.Active;i++){charge.Tick(.02f);Physics2D.Simulate(.02f);}
            check(charge.Phase==RoadOfTheOldKing.Enemies.EnemyAttackPhase.Recovery&&boarBody.position.x<boarHome.x+1.5f&&!charge.HasContact&&player.Health.Health==player.Health.MaxHealth&&!pursuit.IsWallStunned,"swept charge stops at thin, invisible walls without damage through them or a stun");
            wall.SetActive(false);
            // Boar duel, 28 Oct: wall stun only head-on into a visible obstacle; armour only while charging; close tusk sweep; no follow-up.
            Func<GameObject,bool> chargeInto=(obstacle)=>{resetBoar();move(boarHome+Vector2.right*5);Physics2D.SyncTransforms();pursuit.TryBeginAttack(spec,player,Vector2.right);charge.Tick(spec.windup);
                for(int i=0;i<45&&charge.Phase==RoadOfTheOldKing.Enemies.EnemyAttackPhase.Active;i++){charge.Tick(.02f);Physics2D.Simulate(.02f);}
                bool stunned=charge.Phase==RoadOfTheOldKing.Enemies.EnemyAttackPhase.Recovery&&pursuit.IsWallStunned;obstacle.SetActive(false);return stunned;};
            // It must draw where it is met (15 Nov): a white square scaled to the same .5 x 4 footprint as its collider.
            var rock=new GameObject("Ability verification rock");created.Add(rock);rock.transform.position=boarHome+Vector2.right*3;rock.transform.localScale=new Vector3(.5f,4,1);rock.AddComponent<BoxCollider2D>().size=Vector2.one;rock.AddComponent<SpriteRenderer>().sprite=AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Art/Sprites/WhiteSquare.png");Physics2D.SyncTransforms();
            resetBoar();move(boarHome+Vector2.right*5);pursuit.TryBeginAttack(spec,player,Vector2.right);charge.Tick(spec.windup);
            for(int i=0;i<45&&charge.Phase==RoadOfTheOldKing.Enemies.EnemyAttackPhase.Active;i++){charge.Tick(.02f);Physics2D.Simulate(.02f);}
            check(charge.Phase==RoadOfTheOldKing.Enemies.EnemyAttackPhase.Recovery&&pursuit.IsWallStunned&&player.Health.Health==player.Health.MaxHealth,"head-on charge into a visible wall stuns the boar");
            charge.Tick(spec.recovery+.05f);check(charge.IsRunning&&boarBody.linearVelocity==Vector2.zero,"wall stun outlasts the normal recovery");
            charge.Tick(spec.wallStunRecovery-spec.recovery);check(!charge.IsRunning&&!pursuit.IsWallStunned,"wall stun ends at its authored length");
            rock.SetActive(true);rock.transform.rotation=Quaternion.Euler(0,0,50);check(!chargeInto(rock),"a grazing wall contact does not stun");rock.transform.rotation=Quaternion.identity;
            // Real props keep their art beside the collider (15 Nov): a boulder's on a sibling map next to its hidden collision
            // map, a fence's on an Art child. Each is placed so its face is square across the charge, 3 units out.
            var boulder=spawn("Assets/Prefabs/Environment/Shared/Boulder.prefab",boarHome+new Vector2(3,-.5f));Physics2D.SyncTransforms();
            check(chargeInto(boulder),"a head-on charge into a real boulder stuns the boar");charge.Tick(spec.wallStunRecovery+.05f);
            var fence=spawn("Assets/Prefabs/Environment/Shared/Fence_Vertical.prefab",boarHome+new Vector2(3-.47f+.155f,-1.25f));Physics2D.SyncTransforms();
            check(chargeInto(fence),"a head-on charge into a real fence stuns the boar");charge.Tick(spec.wallStunRecovery+.05f);
            var blocker=spawn("Assets/Prefabs/Combat/MossbackBoar.prefab",boarHome+Vector2.right*3);blocker.GetComponent<RoadOfTheOldKing.Enemies.PursuitBrain>().enabled=false;Physics2D.SyncTransforms();
            check(!chargeInto(blocker),"running into another enemy does not stun");
            resetBoar();move(boarHome+Vector2.right*4);pursuitTick.Invoke(pursuit,new object[]{.02f});pursuitTick.Invoke(pursuit,new object[]{spec.trackingTime});
            check(charge.IsLocked&&charge.Phase==RoadOfTheOldKing.Enemies.EnemyAttackPhase.Windup&&!boarReaction.Armored,"the locked charge windup is still unarmoured");
            boarHp.DebugReceiveHit(new RoadOfTheOldKing.Combat.CombatHit(victim,RoadOfTheOldKing.Combat.AttackKind.LightChop,10,Vector2.left,3,.3f));
            check(charge.IsRunning&&!boarReaction.IsStaggered,"one chop no longer stops the charge windup (3 Nov)");
            boarHp.DebugReceiveHit(new RoadOfTheOldKing.Combat.CombatHit(victim,RoadOfTheOldKing.Combat.AttackKind.LightChop,25,Vector2.left,3,.3f));
            check(!charge.IsRunning&&boarReaction.IsStaggered,"a combo before the charge starts still interrupts it");
            resetBoar();move(boarHome+Vector2.right*4);pursuitTick.Invoke(pursuit,new object[]{.02f});
            boarHp.DebugReceiveHit(new RoadOfTheOldKing.Combat.CombatHit(victim,RoadOfTheOldKing.Combat.AttackKind.Throw,15,Vector2.left,3,.3f));
            check(charge.IsRunning&&!boarReaction.IsStaggered&&boarHp.Health==boarHp.MaxHealth-15,"a thrown axe damages the boar without breaking its poise (28 Oct)");
            resetBoar();move(boarHome+Vector2.right);pursuitTick.Invoke(pursuit,new object[]{.02f});
            check(pursuit.State==RoadOfTheOldKing.Enemies.PursuitState.Windup&&pursuit.IsCloseAttack&&!pursuit.IsChargeAttack&&pursuit.AttackArc==150,"a close player draws the tusk sweep instead of a charge");
            pursuitTick.Invoke(pursuit,new object[]{.4f});check(charge.IsLocked&&!boarReaction.Armored,"the tusk sweep is never armoured");
            pursuitTick.Invoke(pursuit,new object[]{.25f});pursuitTick.Invoke(pursuit,new object[]{.02f});
            check(player.Health.Health==player.Health.MaxHealth-14,"the tusk sweep lands its authored damage");
            resetBoar();move(boarHome+Vector2.right*5);pursuitTick.Invoke(pursuit,new object[]{.02f});pursuitTick.Invoke(pursuit,new object[]{.4f});
            move(boarHome+new Vector2(7.5f,1.3f));Physics2D.SyncTransforms();pursuitTick.Invoke(pursuit,new object[]{spec.windup});
            for(int i=0;i<45&&pursuit.State==RoadOfTheOldKing.Enemies.PursuitState.Striking;i++){pursuitTick.Invoke(pursuit,new object[]{.02f});Physics2D.Simulate(.02f);}
            pursuitTick.Invoke(pursuit,new object[]{.02f});
            check(pursuit.State==RoadOfTheOldKing.Enemies.PursuitState.Recovering&&!pursuit.IsFollowUp&&!pursuit.IsCloseAttack&&player.Health.Health==player.Health.MaxHealth&&Vector2.Distance(boarBody.position,player.transform.position)<=1.6f,"a missed charge always ends in its recovery, even with the player in sweep reach");
            resetBoar();move(boarHome+Vector2.right*4);pursuitTick.Invoke(pursuit,new object[]{.02f});
            check(pursuit.State==RoadOfTheOldKing.Enemies.PursuitState.Windup&&charge.IsRunning,"pursuit policy chooses its authored attack");
            boarHp.DebugReceiveHit(new RoadOfTheOldKing.Combat.CombatHit(victim,RoadOfTheOldKing.Combat.AttackKind.LightChop,30,Vector2.left,3,.3f));
            impulse=boarBody.linearVelocity.x;pursuitTick.Invoke(pursuit,new object[]{.02f});
            check(!charge.IsRunning&&boarReaction.IsStaggered&&impulse<0&&boarBody.linearVelocity.x==impulse,"pursuit stagger cancels action and preserves knockback");
            resetBoar();move(boarHome+Vector2.right*4);pursuitTick.Invoke(pursuit,new object[]{.02f});pursuitTick.Invoke(pursuit,new object[]{spec.windup});
            boarHp.DebugReceiveHit(new RoadOfTheOldKing.Combat.CombatHit(victim,RoadOfTheOldKing.Combat.AttackKind.LightChop,1,Vector2.left,3,.3f));
            check(charge.IsRunning&&boarReaction.Armored&&!boarReaction.IsStaggered,"the charge itself is armoured: a hit damages but does not cancel it");boarReaction.Armored=false;
            boarHp.DebugReceiveHit(new RoadOfTheOldKing.Combat.CombatHit(victim,RoadOfTheOldKing.Combat.AttackKind.LightChop,30,Vector2.left,3,.3f));
            check(!charge.IsRunning&&boarReaction.IsStaggered,"an unarmoured stagger still interrupts an active action");
            resetBoar();move(boarHome+Vector2.right*4);pursuitTick.Invoke(pursuit,new object[]{.02f});
            boarHp.DebugReceiveHit(new RoadOfTheOldKing.Combat.CombatHit(victim,RoadOfTheOldKing.Combat.AttackKind.LightChop,999,Vector2.left,0,0));
            check(pursuit.IsDefeated&&!charge.IsRunning&&!boarShape.enabled,"pursuit death releases action and collision");
            var boarVisit=pursuit.CaptureVisitState();pursuit.ResetOnRest();
            check(!pursuit.IsDefeated&&!charge.IsRunning&&boarHp.Health==90&&boarShape.enabled&&boarBody.position==boarHome,"pursuit rest restores home and health");
            pursuit.RestoreVisitState(boarVisit);check(pursuit.IsDefeated&&!charge.IsRunning&&!boarShape.enabled,"pursuit visit restores a corpse without an active action");
            resetBoar();move(boarHome+Vector2.right*4);pursuitTick.Invoke(pursuit,new object[]{.02f});pursuit.enabled=false;
            check(!charge.IsRunning&&boarBody.linearVelocity==Vector2.zero,"pursuit disable releases action ownership");pursuit.enabled=true;
            check(pursuit.State==RoadOfTheOldKing.Enemies.PursuitState.Idle,"re-enable cannot resume a cancelled pursuit telegraph");
            resetBoar();move(boarHome+Vector2.right*20);pursuitTick.Invoke(pursuit,new object[]{.02f});
            check(!charge.IsRunning&&!pursuit.IsAware,"pursuit leash prevents distant commitment");
            var second=spawn("Assets/Prefabs/Combat/RoadScavenger.prefab",new Vector2(1040,1000));
            var secondBrain=second.GetComponent<RoadOfTheOldKing.Enemies.PursuitBrain>();var secondAction=secondBrain.Action;
            secondBrain.GetType().GetField("target",flags).SetValue(secondBrain,player);
            move((Vector2)second.transform.position+Vector2.right*.9f);
            // The scavenger's overhead is its stationary arc; its main step-in moves (duel section below).
            var meleeSpec=(RoadOfTheOldKing.Enemies.EnemyAttackSpec)secondBrain.GetType().GetProperty("CloseSettings",flags).GetValue(secondBrain,null);
            check(secondAction!=charge&&secondBrain.TryBeginAttack(meleeSpec,player,Vector2.right)&&!charge.IsRunning,"enemies own independent action clocks");
            secondAction.Tick(meleeSpec.windup);secondAction.Tick(.02f);
            check(!secondAction.IsCharge&&player.Health.Health==player.Health.MaxHealth-meleeSpec.damage&&second.GetComponent<Rigidbody2D>().linearVelocity==Vector2.zero,"stationary melee uses the same runner and authored contact");
            var meleeView=second.GetComponent<RoadOfTheOldKing.Enemies.MeleeSpriteView>();meleeView.GetType().GetMethod("LateUpdate",flags).Invoke(meleeView,null);
            var meleeSprite=(SpriteRenderer)meleeView.GetType().GetField("bodyVisual",flags).GetValue(meleeView);
            check(meleeSprite.sprite!=null&&meleeSprite.sprite.pixelsPerUnit==16,"shared animation set retains native scavenger presentation");
            var hurtbox=second.GetComponentInChildren<RoadOfTheOldKing.Enemies.EnemyHurtbox>();hurtbox.GetType().GetMethod("LateUpdate",flags).Invoke(hurtbox,null);
            check(hurtbox.CanReceiveHits&&ReferenceEquals(second.GetComponent<RoadOfTheOldKing.Enemies.IEnemyFacing>(),secondBrain),"body-hit coverage reads the narrow facing contract");
            // Road Scavenger duel (26 Oct): step-in, one overhead follow-up, promised recovery and spacing during cooldown; no shared turn since 28 Oct.
            var duelist=spawn("Assets/Prefabs/Combat/RoadScavenger.prefab",new Vector2(1080,1000));
            var duel=duelist.GetComponent<RoadOfTheOldKing.Enemies.PursuitBrain>();var duelType=duel.GetType();
            CheckSpearLift(duel, check);
            duelType.GetField("target",flags).SetValue(duel,player);
            var duelTick=duelType.GetMethod("Tick",flags);var duelBody=duelist.GetComponent<Rigidbody2D>();
            var duelHp=duelist.GetComponent<RoadOfTheOldKing.Combat.Damageable>();var duelReaction=duelist.GetComponent<RoadOfTheOldKing.Combat.HitReaction>();
            var duelHome=duelBody.position;
            var stepSpec=(RoadOfTheOldKing.Enemies.EnemyAttackSpec)duelType.GetProperty("Settings",flags).GetValue(duel,null);
            var overSpec=(RoadOfTheOldKing.Enemies.EnemyAttackSpec)duelType.GetProperty("CloseSettings",flags).GetValue(duel,null);
            float duelCooldown=(float)duelType.GetField("attackCooldown",flags).GetValue(duel);
            var invulnerable=player.GetType().GetField("invulnerableUntil",flags);
            Action<float> dstep=dt=>{duelTick.Invoke(duel,new object[]{dt});if(dt>0)Physics2D.Simulate(dt);};
            Action<Vector2> engage=offset=>{duel.ResetOnRest();player.HealAtRest();player.DebugGodMode=false;if(invulnerable!=null)invulnerable.SetValue(player,-1f);
                move(duelHome+offset);duelType.GetMethod("Engage",flags).Invoke(duel,null);};
            check(stepSpec.chargeSpeed>0&&overSpec.chargeSpeed==0&&overSpec.armoredWhenLocked&&overSpec.recovery>stepSpec.recovery,"scavenger pairs a moving step-in with a committed, armoured-when-locked overhead");
            var partner=spawn("Assets/Prefabs/Combat/RoadScavenger.prefab",duelHome+Vector2.right*4.4f);var partnerBrain=partner.GetComponent<RoadOfTheOldKing.Enemies.PursuitBrain>();
            duelType.GetField("target",flags).SetValue(partnerBrain,player);
            engage(Vector2.right*2.2f);duelType.GetMethod("Engage",flags).Invoke(partnerBrain,null);dstep(.02f);duelTick.Invoke(partnerBrain,new object[]{.02f});
            check(duel.State==RoadOfTheOldKing.Enemies.PursuitState.Windup&&partnerBrain.State==RoadOfTheOldKing.Enemies.PursuitState.Windup,"two scavengers commit at once: no shared attack turn (Dark Souls style, 28 Oct)");
            partner.SetActive(false);
            engage(Vector2.right*2.2f);dstep(.02f);
            check(duel.State==RoadOfTheOldKing.Enemies.PursuitState.Windup&&duel.IsChargeAttack&&!duel.IsCloseAttack,"in step range it commits to the step-in");
            move(duelHome+new Vector2(2.2f,.6f));dstep(.1f);
            check(Vector2.Dot(duel.FacingDirection,new Vector2(2.2f,.6f).normalized)>.99f&&!duel.IsLaneLocked,"step-in tracks early in its windup");
            dstep(stepSpec.trackingTime-.12f+.001f);var duelLane=duel.FacingDirection;move(duelHome+new Vector2(2.2f,-.8f));dstep(.02f);
            check(duel.IsLaneLocked&&duel.FacingDirection==duelLane,"step-in locks its lane before contact");
            var duelGround=duelist.GetComponent<RoadOfTheOldKing.Enemies.EnemyAttackGround>();var duelGroundRender=duelGround.GetType().GetMethod("LateUpdate",flags);
            var duelMark=(Material)duelGround.GetType().GetField("material",flags).GetValue(duelGround);var duelGroundView=(MeshRenderer)duelGround.GetType().GetField("view",flags).GetValue(duelGround);
            duelGroundRender.Invoke(duelGround,null);
            check(duelGroundView.enabled&&Mathf.Approximately(duelMark.GetFloat("_Lane"),duel.ChargeDistance+duel.AttackReach)&&Mathf.Approximately(duelMark.GetFloat("_Radius"),duel.AttackReach*Mathf.Sin(duel.AttackArc*.5f*Mathf.Deg2Rad))&&duelMark.GetFloat("_Locked")==1f,"step-in draws a lane exactly as long and wide as it reaches");
            for(int i=0;i<60&&!duel.IsFollowUp&&duel.Action.IsRunning;i++)dstep(.02f);
            check(duel.IsFollowUp&&duel.IsCloseAttack&&duel.State==RoadOfTheOldKing.Enemies.PursuitState.Windup&&player.Health.Health==player.Health.MaxHealth,"a missed step-in with the player still in reach continues into the overhead");
            check(!duelReaction.Armored,"overhead is still interruptible before it locks");
            for(int i=0;i<40&&!duel.IsLaneLocked;i++)dstep(.02f);
            check(duelReaction.Armored,"locked overhead is armoured");
            duelGroundRender.Invoke(duelGround,null);
            check(duelGroundView.enabled&&duelMark.GetFloat("_Lane")==0f&&Mathf.Approximately(duelMark.GetFloat("_Radius"),duel.AttackReach)&&Mathf.Approximately(duelMark.GetFloat("_Arc"),duel.AttackArc/720f),"overhead draws a wedge of its own reach and arc");
            int duelBefore=duelHp.Health;
            duelHp.DebugReceiveHit(new RoadOfTheOldKing.Combat.CombatHit(victim,RoadOfTheOldKing.Combat.AttackKind.LightChop,5,Vector2.left,3,.3f));
            check(duelHp.Health==duelBefore-5&&!duelReaction.IsStaggered&&duel.State==RoadOfTheOldKing.Enemies.PursuitState.Windup,"armour takes damage without interrupting the committed overhead");
            for(int i=0;i<60&&duel.State!=RoadOfTheOldKing.Enemies.PursuitState.Recovering;i++)dstep(.02f);
            check(player.Health.Health==player.Health.MaxHealth-overSpec.damage&&!duelReaction.Armored,"overhead lands its authored damage and drops armour for recovery");
            var recoveryFacing=duel.FacingDirection;move(duelBody.position-recoveryFacing*1.2f);float recovered=0;bool facingHeld=true;
            while(duel.State==RoadOfTheOldKing.Enemies.PursuitState.Recovering&&recovered<3){dstep(.02f);recovered+=.02f;if(duel.State==RoadOfTheOldKing.Enemies.PursuitState.Recovering)facingHeld&=duel.FacingDirection==recoveryFacing;}
            check(recovered>=overSpec.recovery-.03f&&facingHeld,"overhead recovery runs in full with its facing locked, exposing the flank behind it");
            check(!duel.IsFollowUp&&duel.State==RoadOfTheOldKing.Enemies.PursuitState.Holding,"the finished sequence holds its distance during its cooldown");
            for(int i=0;i<Mathf.CeilToInt((duelCooldown+2f)/.02f)&&!duel.Action.IsRunning;i++)dstep(.02f);
            check(duel.Action.IsRunning,"after its cooldown it attacks again");
            engage(Vector2.right*2f);dstep(.02f);
            for(int i=0;i<60&&duel.Action.IsRunning&&duel.State!=RoadOfTheOldKing.Enemies.PursuitState.Recovering;i++)dstep(.02f);
            check(player.Health.Health==player.Health.MaxHealth-stepSpec.damage&&duel.State==RoadOfTheOldKing.Enemies.PursuitState.Recovering&&!duel.IsFollowUp,"a landed step-in ends in its short recovery without a follow-up");
            for(int i=0;i<60&&duel.State==RoadOfTheOldKing.Enemies.PursuitState.Recovering;i++)dstep(.02f);
            check(!duel.IsFollowUp,"its recovery ends the sequence");
            engage(Vector2.right*1f);dstep(.02f);
            check(duel.IsCloseAttack&&!duel.IsFollowUp&&!duel.IsChargeAttack&&duel.State==RoadOfTheOldKing.Enemies.PursuitState.Windup,"a hugging player draws the overhead directly");
            duelHp.DebugReceiveHit(new RoadOfTheOldKing.Combat.CombatHit(victim,RoadOfTheOldKing.Combat.AttackKind.LightChop,10,Vector2.left,3,.3f));dstep(.02f);
            check(duel.Action.IsRunning&&!duelReaction.IsStaggered,"one chop no longer interrupts a scavenger (3 Nov)");
            duelHp.DebugReceiveHit(new RoadOfTheOldKing.Combat.CombatHit(victim,RoadOfTheOldKing.Combat.AttackKind.LightChop,25,Vector2.left,3,.3f));dstep(.02f);
            check(!duel.Action.IsRunning&&duelReaction.IsStaggered,"a combo before the overhead locks interrupts it");
            engage(Vector2.right*2f);dstep(.02f);duelHp.DebugReceiveHit(new RoadOfTheOldKing.Combat.CombatHit(victim,RoadOfTheOldKing.Combat.AttackKind.LightChop,999,Vector2.left,0,0));
            check(duel.IsDefeated,"defeat ends the sequence");
            engage(Vector2.right*1f);for(int i=0;i<30&&!duelReaction.Armored;i++)dstep(.02f);duel.enabled=false;
            check(!duelReaction.Armored&&!duel.Action.IsRunning,"disable clears armour and the action");duel.enabled=true;
            // Reading the player (3 Nov): a committed player draws a reacting enemy in, after a beat, and openings stay promises.
            // The stand-in target would block sight, as any body in the way does.
            move(duelHome+Vector2.down*40);
            var reader=spawn("Assets/Prefabs/Player/Player.prefab",duelHome+Vector2.right*30);
            var readHealth=reader.GetComponent<RoadOfTheOldKing.Player.PlayerHealth>();readHealth.DebugGodMode=true;
            var readBody=reader.GetComponent<Rigidbody2D>();var readFlask=reader.GetComponent<RoadOfTheOldKing.Player.PlayerFlask>();
            var readAxeRoot=spawn("Assets/Prefabs/Weapons/Axe.prefab",duelHome+Vector2.right*30);var readAxe=readAxeRoot.GetComponent<RoadOfTheOldKing.Weapons.AxeWeapon>();
            check(reader.GetComponent<RoadOfTheOldKing.Player.PlayerCombatController>().TryEquip(readAxe),"the reading checks have an armed player");
            var duelTarget=duelType.GetField("target",flags);duelTarget.SetValue(duel,readHealth);
            var duelCool=duelType.GetField("cooldown",flags);var duelEngage=duelType.GetMethod("Engage",flags);
            Action<Vector2> readAt=offset=>{duel.ResetOnRest();reader.transform.position=duelHome+offset;readBody.position=duelHome+offset;Physics2D.SyncTransforms();duelEngage.Invoke(duel,null);};
            readAt(Vector2.right*2.2f);duelCool.SetValue(duel,1f);dstep(.1f);
            check(duel.State==RoadOfTheOldKing.Enemies.PursuitState.Holding&&Mathf.Abs((float)duelCool.GetValue(duel)-.9f)<.001f,"an armed, idle player gets the ordinary cooldown");
            check(readFlask.TryDrink(),"the reading player drinks");
            dstep(.1f);check(duel.State==RoadOfTheOldKing.Enemies.PursuitState.Holding&&Mathf.Abs((float)duelCool.GetValue(duel)-.8f)<.001f,"it doesn't react on the instant");
            dstep(.1f);check(duel.State==RoadOfTheOldKing.Enemies.PursuitState.Pursuing&&Mathf.Abs((float)duelCool.GetValue(duel)-.5f)<.001f,"a drinking player draws it in and runs its cooldown down three times as fast");
            readAt(Vector2.right*2f);dstep(.02f);
            for(int i=0;i<60&&duel.State!=RoadOfTheOldKing.Enemies.PursuitState.Recovering;i++)dstep(.02f);
            float readRecovered=0;while(duel.State==RoadOfTheOldKing.Enemies.PursuitState.Recovering&&readRecovered<3){dstep(.02f);readRecovered+=.02f;}
            check(readRecovered>=stepSpec.recovery-.03f,"a committed player doesn't cut its recovery short");
            var axeType=readAxe.GetType();var launch=axeType.GetMethod("LaunchThrow",flags);axeType.GetField("attackDirection",flags).SetValue(readAxe,Vector2.left);
            duelType.GetField("sidestepChance",flags).SetValue(duel,1f);
            readAt(Vector2.right*5f);dstep(.02f);float readStartY=duelBody.position.y;
            launch.Invoke(readAxe,null);dstep(.02f);
            check(duel.State==RoadOfTheOldKing.Enemies.PursuitState.Sidestepping,"an axe thrown straight at it makes it step aside");
            for(int i=0;i<30&&duel.State==RoadOfTheOldKing.Enemies.PursuitState.Sidestepping;i++)dstep(.02f);
            check(Mathf.Abs(duelBody.position.y-readStartY)>1f&&duel.State!=RoadOfTheOldKing.Enemies.PursuitState.Sidestepping,"it steps off the line and goes back to the fight");
            launch.Invoke(readAxe,null);dstep(.02f);
            check(duel.State!=RoadOfTheOldKing.Enemies.PursuitState.Sidestepping,"it can't sidestep again straight away");
            readAt(Vector2.right*2f);dstep(.02f);
            for(int i=0;i<60&&duel.State!=RoadOfTheOldKing.Enemies.PursuitState.Recovering;i++)dstep(.02f);
            launch.Invoke(readAxe,null);dstep(.02f);
            check(duel.State==RoadOfTheOldKing.Enemies.PursuitState.Recovering,"a throw during its recovery doesn't get it out");
            duelTarget.SetValue(duel,player);
            duelTarget.SetValue(pursuit,readHealth);resetBoar();reader.transform.position=boarHome+Vector2.right*4;readBody.position=boarHome+Vector2.right*4;Physics2D.SyncTransforms();
            duelEngage.Invoke(pursuit,null);pursuitTick.Invoke(pursuit,new object[]{.16f});
            var quickSpec=(RoadOfTheOldKing.Enemies.EnemyAttackSpec)duelType.GetField("current",flags).GetValue(pursuit);
            check(pursuit.State==RoadOfTheOldKing.Enemies.PursuitState.Windup&&Mathf.Approximately(quickSpec.windup,spec.windup*.75f)&&Mathf.Approximately(quickSpec.trackingTime,quickSpec.windup-(spec.windup-spec.trackingTime)),"against a committed player a boar's windup shortens, and it still locks as close to the blow");
            resetBoar();duelTarget.SetValue(pursuit,player);
            Func<string,string,float> authored=(prefabName,field)=>(float)duelType.GetField(field,flags).GetValue(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Combat/"+prefabName+".prefab").GetComponent<RoadOfTheOldKing.Enemies.PursuitBrain>());
            check(authored("RoadScavenger","exposedCooldownRate")>1f&&authored("ThornRat","exposedCooldownRate")>1f&&authored("MossbackBoar","exposedWindupScale")<1f,"scavengers, rats and boars read the player");
            check(authored("RoadScavenger","sidestepChance")>0f&&authored("ThornRat","sidestepChance")==0f&&authored("MossbackBoar","sidestepChance")==0f,"only scavengers sidestep throws");
            check(authored("BrokenWatcher","exposedCooldownRate")==1f&&authored("BrokenWatcher","exposedWindupScale")==1f&&authored("BrokenWatcher","sidestepChance")==0f,"the Watcher doesn't read the player");
            reader.SetActive(false);readAxeRoot.SetActive(false);
            // Thorn Rat (28 Oct): dart, nip and retreat on the shared pursuit brain; two chops kill (3 Nov); no coins.
            var ratRoot=spawn("Assets/Prefabs/Combat/ThornRat.prefab",new Vector2(1120,1000));var rat=ratRoot.GetComponent<RoadOfTheOldKing.Enemies.PursuitBrain>();
            duelType.GetField("target",flags).SetValue(rat,player);var ratBody=ratRoot.GetComponent<Rigidbody2D>();var ratHp=ratRoot.GetComponent<RoadOfTheOldKing.Combat.Damageable>();var ratHome=ratBody.position;
            var nipSpec=(RoadOfTheOldKing.Enemies.EnemyAttackSpec)duelType.GetProperty("Settings",flags).GetValue(rat,null);
            Action<float> rstep=dt=>{duelTick.Invoke(rat,new object[]{dt});if(dt>0)Physics2D.Simulate(dt);};
            rat.ResetOnRest();player.HealAtRest();player.DebugGodMode=false;if(invulnerable!=null)invulnerable.SetValue(player,-1f);move(ratHome+Vector2.right*1.8f);duelType.GetMethod("Engage",flags).Invoke(rat,null);
            check(ratHp.MaxHealth==20&&ratRoot.GetComponent("EnemyCoinDrop")==null&&nipSpec.chargeSpeed>0&&nipSpec.damage==6,"thorn rat: 20 health, no coin drop, a 6-damage dart");
            rstep(.02f);check(rat.State==RoadOfTheOldKing.Enemies.PursuitState.Windup&&rat.IsChargeAttack&&!rat.IsLaneLocked,"in range the rat crouches into its dart, still tracking");
            for(int i=0;i<40&&rat.State!=RoadOfTheOldKing.Enemies.PursuitState.Recovering;i++)rstep(.02f);
            check(player.Health.Health==player.Health.MaxHealth-6&&rat.State==RoadOfTheOldKing.Enemies.PursuitState.Recovering,"the dart nips once for its authored damage");
            for(int i=0;i<30&&rat.State==RoadOfTheOldKing.Enemies.PursuitState.Recovering;i++)rstep(.02f);rstep(.02f);
            check(rat.State==RoadOfTheOldKing.Enemies.PursuitState.Holding&&!rat.Action.IsRunning,"after the nip it backs off to its holding distance");
            var ratCooldown=(float)duelType.GetField("cooldown",flags).GetValue(rat);float ratBase=(float)duelType.GetField("attackCooldown",flags).GetValue(rat),ratSpread=(float)duelType.GetField("cooldownJitter",flags).GetValue(rat);check(ratSpread>0&&ratCooldown>=ratBase-.05f&&ratCooldown<=ratBase+ratSpread,"its cooldown carries a per-rat random spread");
            for(int i=0;i<120&&!rat.Action.IsRunning;i++)rstep(.02f);check(rat.Action.IsRunning,"it darts in again after the cooldown");
            ratHp.DebugReceiveHit(new RoadOfTheOldKing.Combat.CombatHit(victim,RoadOfTheOldKing.Combat.AttackKind.LightChop,10,Vector2.left,3,.3f));check(!rat.IsDefeated&&ratHp.Health==ratHp.MaxHealth-10,"one light chop leaves a rat alive (3 Nov)");
            ratHp.DebugReceiveHit(new RoadOfTheOldKing.Combat.CombatHit(victim,RoadOfTheOldKing.Combat.AttackKind.LightChop,10,Vector2.left,3,.3f));check(rat.IsDefeated,"the second chop kills it");
            ratRoot.SetActive(false);
            // Broken Watcher guardian (28 Oct): dormant until near or struck, rises without acting, slam at range, sweep up close.
            var wRoot=spawn("Assets/Prefabs/Combat/BrokenWatcher.prefab",new Vector2(1160,1000));var watcher=wRoot.GetComponent<RoadOfTheOldKing.Enemies.PursuitBrain>();
            duelType.GetField("target",flags).SetValue(watcher,player);duelType.GetMethod("Start",flags).Invoke(watcher,null);var wHp=wRoot.GetComponent<RoadOfTheOldKing.Combat.Damageable>();var wHome=(Vector2)wRoot.transform.position;
            Action<float> wstep=dt=>{duelTick.Invoke(watcher,new object[]{dt});if(dt>0)Physics2D.Simulate(dt);};
            float wakeTime=(float)duelType.GetField("wakeDuration",flags).GetValue(watcher);
            player.HealAtRest();move(wHome+Vector2.down*9);wstep(.02f);
            check(watcher.IsDormant&&!watcher.IsAware&&watcher.FacingDirection==Vector2.down,"the Watcher sits dormant, facing its approach, while the player is far");
            move(wHome+Vector2.down*5);wstep(.02f);check(watcher.IsWaking&&!watcher.Action.IsRunning,"coming near wakes it");
            move(wHome+Vector2.down*3.2f);wstep(wakeTime*.5f);check(watcher.IsWaking&&!watcher.Action.IsRunning,"it cannot attack while it rises, even with the player in reach");
            wstep(wakeTime);wstep(.02f);check(watcher.IsAware&&watcher.State==RoadOfTheOldKing.Enemies.PursuitState.Windup&&!watcher.IsCloseAttack&&watcher.AttackArc==360&&watcher.ImpactShake>0,"risen, it slams: a full circle that shakes the screen, answered by backing off");
            // 18 Nov: the slam is a full circle, so it pushes a player standing behind it away, not along its facing into it.
            { var pb=player.GetComponent<Rigidbody2D>();player.HealAtRest();int before=player.Health.Health;move(wHome+Vector2.up*2.5f);pb.linearVelocity=Vector2.zero;
              for(int i=0;i<150&&player.Health.Health==before;i++){wstep(.02f);if(player.Health.Health==before)pb.linearVelocity=Vector2.zero;}
              check(player.Health.Health<before&&pb.linearVelocity.y>.01f,"a slam pushes a player behind it away from it (push "+pb.linearVelocity+")"); }
            watcher.ResetOnRest();check(watcher.IsDormant&&wHp.Health==wHp.MaxHealth,"a reset puts it back to sleep at full health");
            move(wHome+Vector2.down*9);wHp.DebugReceiveHit(new RoadOfTheOldKing.Combat.CombatHit(victim,RoadOfTheOldKing.Combat.AttackKind.Throw,15,Vector2.up,0,0));wstep(.02f);check(watcher.IsWaking,"striking it from range wakes it");
            watcher.ResetOnRest();move(wHome+Vector2.down*1.2f);wstep(.02f);wstep(wakeTime+.02f);wstep(.02f);
            check(watcher.State==RoadOfTheOldKing.Enemies.PursuitState.Windup&&watcher.IsCloseAttack&&watcher.AttackArc==170,"up close it sweeps: a wide arc answered by stepping back");
            // Boss bar (28 Oct): engaged from the wake until rest; the overhead bar is replaced; a fall stays engaged so the HUD can drain it.
            var bossBar=wRoot.GetComponent<RoadOfTheOldKing.Enemies.BossHealthBar>();var bossUpdate=bossBar.GetType().GetMethod("Update",flags);
            check(bossBar!=null&&!wRoot.GetComponent<RoadOfTheOldKing.Enemies.EnemyHealthIndicator>().enabled,"the Watcher is a named boss and its overhead bar is off");
            bossUpdate.Invoke(bossBar,null);check(RoadOfTheOldKing.Enemies.BossHealthBar.Engaged==bossBar&&bossBar.BossName=="Broken Watcher","the boss bar shows once it has risen");
            watcher.ResetOnRest();bossUpdate.Invoke(bossBar,null);check(RoadOfTheOldKing.Enemies.BossHealthBar.Engaged==null,"back at rest, no boss bar");
            move(wHome+Vector2.down*5);wstep(.02f);bossUpdate.Invoke(bossBar,null);check(RoadOfTheOldKing.Enemies.BossHealthBar.Engaged==bossBar,"the bar appears as it begins to wake");
            wHp.DebugReceiveHit(new RoadOfTheOldKing.Combat.CombatHit(victim,RoadOfTheOldKing.Combat.AttackKind.LightChop,26,Vector2.up,0,0));check(Mathf.Abs(bossBar.Fraction-(1f-26f/wHp.MaxHealth))<.001f,"the bar reads the same health combat uses");
            wHp.DebugReceiveHit(new RoadOfTheOldKing.Combat.CombatHit(victim,RoadOfTheOldKing.Combat.AttackKind.LightChop,wHp.MaxHealth,Vector2.up,0,0));wstep(.02f);bossUpdate.Invoke(bossBar,null);
            check(!bossBar.IsAlive&&RoadOfTheOldKing.Enemies.BossHealthBar.Engaged==bossBar,"on defeat it stays engaged so the HUD empties and fades the bar");
            wRoot.SetActive(false);check(RoadOfTheOldKing.Enemies.BossHealthBar.Engaged==null,"a disabled boss leaves no bar");
            check(RoadOfTheOldKing.Progression.GameSession.Instance==null,"checks created no game session");
        } finally {
            foreach(var obj in created)if(obj!=null)UnityEngine.Object.DestroyImmediate(obj);
            Physics2D.simulationMode=simulation;UnityEngine.Random.state=random;
        }
        return "PASS "+passed.Count+"\n"+string.Join("\n",passed.ToArray());
    }

    private static void CheckSpearLift(PursuitBrain brain, Action<bool, string> check)
    {
        const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        var body = brain.GetComponent<MeleeSpriteView>();
        var spear = brain.GetComponent<EnemyWeaponView>();
        var weapon = brain.transform.Find("Weapon");
        var bodyUpdate = typeof(MeleeSpriteView).GetMethod("LateUpdate", flags);
        var weaponUpdate = typeof(EnemyWeaponView).GetMethod("LateUpdate", flags);
        var setState = typeof(PursuitBrain).GetMethod("SetState", flags);
        var animationField = typeof(MeleeSpriteView).GetField("animations", flags);
        var authored = body.Animations;
        var settings = UnityEngine.Object.Instantiate(authored);
        var walk = ScriptableObject.CreateInstance<DirectionalSpriteAnimation>();
        float Draw(float distance)
        {
            brain.transform.position += Vector3.right * distance;
            bodyUpdate.Invoke(body, null);
            weaponUpdate.Invoke(spear, null);
            return body.BodyVisual.transform.InverseTransformPoint(weapon.position).y * 16f;
        }
        try
        {
            int facing = DirectionalSpriteAnimation.Octant(brain.FacingDirection);
            int rest = authored.rotations.Height(facing, 0);
            var frames = new[] { authored.walk.Frame(facing, 0), authored.walk.Frame(facing, 1) };
            walk.SetFrames(facing, frames, new[] { rest, rest + 2 });
            settings.walk = walk;
            settings.run = null;
            settings.walkCycleLength = 1f;
            animationField.SetValue(body, settings);
            float carry = Draw(0);
            check(Mathf.Approximately(Draw(.25f), carry) && body.BodyVisual.sprite == frames[0], "Flat gait frame keeps the carried grip level");
            check(Mathf.Approximately(Draw(.5f), carry + 2) && body.BodyVisual.sprite == frames[1], "Spear follows the displayed high gait frame by two pixels");
            setState.Invoke(brain, new object[] { PursuitState.Holding, 0f });
            float level = Draw(0);
            check(body.GaitLift == 0 && Mathf.Approximately(Draw(.125f), level + 2), "The levelled spear bobs only while the guard steps");
            setState.Invoke(brain, new object[] { PursuitState.Windup, 1f });
            check(Mathf.Approximately(Draw(.125f), level) && body.GaitLift == 0, "Attack takes the grip back from the moving guard");
            setState.Invoke(brain, new object[] { PursuitState.Holding, 0f });
            walk.SetFrames(facing, frames);
            check(Mathf.Approximately(Draw(.25f), level) && body.GaitLift == 0, "A gait without measured heights keeps the grip level");
        }
        finally
        {
            animationField.SetValue(body, authored);
            brain.ResetOnRest();
            UnityEngine.Object.DestroyImmediate(walk);
            UnityEngine.Object.DestroyImmediate(settings);
        }
    }
}
#endif
