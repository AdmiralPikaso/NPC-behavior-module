extends SceneTree
# Headless regression: fire at crouched actors from both sides of each cover.
func _initialize():
 run.call_deferred()

func run():
 var arena=load("res://scenes/arena/ArenaV2Squad8.tscn").instantiate()
 root.add_child(arena)
 current_scene=arena
 arena.set_physics_process(false)
 var player=arena.get_node("Player")
 var npc=load("res://scenes/actors/NpcAgent.tscn").instantiate()
 npc.Behaviour=0
 arena.add_child(npc)
 for actor in [player,npc]:
  actor.set_physics_process(false)
  actor.set_process(false)
  actor.FireCooldown=0.0
  actor.MagazineSize=0
  actor.Invulnerable=false
  actor.ShotDamage=1
  actor.FireballCooldown=0
  actor.FireballDamage=1
 await physics_frame
 var shots=0
 var failed=0
 for target in [player,npc]:
  var shooter=npc if target==player else player
  if not target.SetCrouching(true) or not shooter.SetCrouching(false):
   failed+=1
  for group in arena.get_node("ArenaDecor/Cover").get_children():
   var body=arena.get_node("NavigationRegion3D/"+str(group.name))
   var size=body.get_node("Shape").shape.size
   for side in [-1,1]:
    var axis=body.global_basis.z*side
    var center=body.global_position*Vector3(1,0,1)
    target.global_position=center+axis*(size.z/2+0.75)
    shooter.global_position=center-axis*(size.z/2+1.5)
    shooter.get_node("Visual").global_rotation=Vector3(0,atan2(axis.x,axis.z),0)
    await physics_frame
    for h in [0.35,0.7,1.05,1.19]:
     var before=target.Health
     if not shooter.Fire(target.global_position+Vector3.UP*h) or target.Health!=before:
      print("FAIL ",group.name," ",target.name," ",h)
      failed+=1
     shots+=1
  target.global_position=Vector3(0,0,30)
  shooter.global_position=Vector3(0,0,26)
  shooter.get_node("Visual").global_rotation=Vector3.ZERO
  await physics_frame
  var old=target.Health
  if not shooter.Fire(target.global_position+Vector3.UP*0.7) or target.Health>=old:
   print("FAIL open ",target.name)
   failed+=1
  # Central wooden barricade, with the shooter nearly touching it.
  shooter.global_position=Vector3(0.85,0,-1.67)
  target.global_position=Vector3(0.85,0,0.05)
  shooter.SetCrouching(true)
  await physics_frame
  old=target.Health
  if not shooter.Fire(target.global_position+Vector3.UP*0.7) or target.Health!=old:
   print("FAIL close ",target.name)
   failed+=1
  shooter.global_position=Vector3(0.85,0,-3.5)
  shooter.SetCrouching(false)
  await physics_frame
  var ball=shooter.ThrowFireball(target.global_position+Vector3.UP*1.05)
  if not ball: failed+=1
  for i in 18: await physics_frame
  if target.Health!=old:
   print("FAIL fireball ",target.name)
   failed+=1
  target.SetCrouching(false)
  await physics_frame
  if not shooter.Fire(target.global_position+Vector3.UP*1.6) or target.Health>=old:
   print("FAIL standing ",target.name)
   failed+=1
 print("CHECK shots ",shots," failed ",failed)
 quit(1 if failed else 0)
