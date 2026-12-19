@tool
extends Node3D
## Dress the existing V2 geometry without adding or moving physics bodies.
const SYNTY := "res://assets/Synty/PolygonDarkFantasy/"

const RESOLUTION := 256
var noise := FastNoiseLite.new()
var rng := RandomNumberGenerator.new()
var batches := {}
@onready var decor: Node3D = $"../ArenaDecor"
@onready var region: NavigationRegion3D = $"../NavigationRegion3D"

func _ready() -> void:
 rng.seed = 314159
 noise.seed = 41
 noise.frequency = 0.32
 # Match by name, never by the old cemetery positions.
 decor.position = Vector3.ZERO
 for group: Node3D in decor.get_node("Cover").get_children():
  var body := region.get_node(NodePath(group.name)) as StaticBody3D
  detail_cover(group)
  fit_cover(group,body.get_node("Shape"))
 for gate in decor.get_node("Border").get_children():
  if gate.name.begins_with("Bld_Gates"): fit_doors(gate)
 if Engine.is_editor_hint(): return
 var world := $"../WorldEnvironment" as WorldEnvironment
 var env := world.environment.duplicate() as Environment
 world.environment = env
 env.fog_enabled = true
 env.fog_light_color = Color("888997")
 env.fog_density = 0.005
 env.fog_light_energy = 0.55
 for patch in decor.get_node("Scatter").get_children():
  if patch.name.contains("Round"): patch.hide()
 env.fog_sky_affect = 0.28
 paint_ground()
 plant_edges()
 flush_batches()
 build_collisions()

# Fit the complete visible model to the original box, including rotated walls.
func fit_cover(group: Node3D, collider: CollisionShape3D) -> void:
 var box := collider.shape as BoxShape3D
 var bounds := AABB()
 var first := true
 var inverse := group.global_transform.affine_inverse()
 for mesh: MeshInstance3D in group.find_children("*","MeshInstance3D",true,false):
  if not mesh.is_visible_in_tree() or not mesh.mesh: continue
  var local := (inverse * mesh.global_transform) * mesh.get_aabb()
  bounds = local if first else bounds.merge(local)
  first = false
 if first:
  push_error("No model for "+String(group.name))
  return
 var axes := Basis.from_scale(box.size / bounds.size)
 group.global_transform = collider.global_transform * Transform3D(axes,-(axes * bounds.get_center()))

# Keep a worn route from the gates to the nave and a fork toward each flank.
func grass_at(x: float, z: float) -> float:
 var n := noise.get_noise_2d(x,z)
 var main := absf(x - 2.8*sin((20-z)*0.23))
 var fork := absf(z - 6.5 + 0.62*absf(x) + 1.4*sin(x*0.52))
 return smoothstep(0.65,2.4,minf(main,fork)+n*1.6)

func paint_ground() -> void:
 var ground := decor.get_node("Floor/Ground") as MeshInstance3D
 var plane := ground.mesh.duplicate() as PlaneMesh
 plane.subdivide_width = RESOLUTION-1
 plane.subdivide_depth = RESOLUTION-1
 var arrays := plane.get_mesh_arrays()
 var colors := PackedColorArray()
 for p: Vector3 in arrays[Mesh.ARRAY_VERTEX]:
  var n := noise.get_noise_2d(p.x*2,p.z*2)
  var moss := Color("555d39").lerp(Color("909059"),clampf(0.45+n,0,1))
  var soil := Color("a28970").lerp(Color("70624f"),0.5+n*0.5)
  var grass := grass_at(p.x,p.z)
  var tint := soil.lerp(moss,grass).srgb_to_linear()
  tint.a = clampf(0.86-grass+n*0.48,0,1)
  colors.append(tint)
 arrays[Mesh.ARRAY_COLOR] = colors
 var mesh := ArrayMesh.new()
 mesh.add_surface_from_arrays(Mesh.PRIMITIVE_TRIANGLES,arrays)
 var tiles := decor.get_node("Floor/NaveTiles") as MeshInstance3D
 var tile_mat := tiles.mesh.surface_get_material(0) as StandardMaterial3D
 var mat := ShaderMaterial.new()
 mat.shader = preload("res://scenes/arena/decor/trails.gdshader")
 mat.set_shader_parameter("soil",plane.material.albedo_texture)
 mat.set_shader_parameter("paving",tile_mat.albedo_texture)
 mat.set_shader_parameter("paving_normal",tile_mat.normal_texture)
 mesh.surface_set_material(0,mat)
 ground.mesh = mesh

func plant_edges() -> void:
 for i in 2400:
  var x := rng.randf_range(-19.7,19.7)
  var z := rng.randf_range(-19.7,19.7)
  if z < -8.7 and absf(x) < 14: continue
  if grass_at(x,z) < 0.6 or noise.get_noise_2d(x+64,z) < -0.07: continue
  scatter("Plant_Grass_Patch_01",Vector3(x,0,z),rng.randf_range(0.09,0.22))
 # Clumps along foundations, away from the centre of the lanes.
 for body in region.get_children():
  if not body is StaticBody3D or body.name == "Floor": continue
  var box := body.get_node("Shape").shape as BoxShape3D
  var half := Vector2(box.size.x,box.size.z)*0.5
  for i in int(10*(half.x+half.y)):
   var p := Vector3(rng.randf_range(-half.x,half.x),0,(half.y+rng.randf_range(0.04,0.44))*(-1.0 if i%2 else 1.0))
   p = body.transform*p
   p.y = 0
   var kind := "Plant_Grass_02"
   if i%5==0: kind = "Plant_Fern_01"
   elif i%4==0: kind = "Rocks_Small_02"
   scatter(kind,p,rng.randf_range(0.07,0.23))
 for i in 100:
  var point := Vector3(rng.randf_range(-29,29),-0.1,rng.randf_range(22,31)).rotated(Vector3.UP,(i%4)*PI/2)
  scatter("Rock_0"+str(1+i%4),point,rng.randf_range(0.35,1.3))

func scatter(kind: String, p: Vector3, h: float) -> void:
 if not batches.has(kind):
  var mesh := load(SYNTY+"Models/extracted/SM_Env_"+kind+".res") as Mesh
  batches[kind] = [mesh,[]]
 var bounds: AABB = batches[kind][0].get_aabb()
 var k := minf(h/maxf(0.001,bounds.size.y),h*6/maxf(bounds.size.x,bounds.size.z))
 p.y -= bounds.position.y*k
 batches[kind][1].append(Transform3D(Basis(Vector3.UP,rng.randf_range(0,TAU)).scaled(Vector3.ONE*k),p))

func flush_batches() -> void:
 var material := load(SYNTY+"Materials/Alts/PolygonDarkFantasy_01_A_mat.tres") as Material
 for kind in batches:
  var node := MultiMeshInstance3D.new()
  var instances := MultiMesh.new()
  instances.mesh = batches[kind][0]
  instances.transform_format = MultiMesh.TRANSFORM_3D
  var transforms: Array = batches[kind][1]
  instances.instance_count = transforms.size()
  for i in transforms.size():
   instances.set_instance_transform(i,transforms[i])
  node.name = kind
  node.multimesh = instances
  node.material_override = material
  if kind.begins_with("Plant"): node.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
  add_child(node)

# Fit only the visual mesh. Collision shapes stay in NavigationRegion3D.
func piece(parent: Node3D, id: String, center: Vector3, size: Vector3, yaw := 0.0) -> void:
 var folders := {"Bld":"Building","Env":"Environment","Prop":"Props"}
 var path := SYNTY+"Prefabs/%s/SM_%s.tscn" % [folders[id.get_slice("_",0)],id]
 var item := (load(path) as PackedScene).instantiate() as MeshInstance3D
 # Preserve per-surface materials but discard the prefab collision bodies.
 for child in item.get_children():
  if child is CollisionObject3D: child.free()
 var box := item.mesh.get_aabb()
 var rotation := Basis(Vector3.UP,deg_to_rad(yaw))
 var axes := rotation.scaled(size/(Transform3D(rotation,Vector3.ZERO)*box).size)
 item.transform = Transform3D(axes,center-axes*box.get_center())
 parent.add_child(item)

func detail_cover(group: Node3D) -> void:
 var id := String(group.name)
 # Keep the original sculptures, stone benches and two of the sarcophagi.
 if id in ["BlockW","BlockE","BlockNE","BlockSW","SideNW","SideNE"]:
  return
 if id.begins_with("Wall") or id.begins_with("Long"):
  # Preserve the solid masonry behind the carved buttresses and ivy.
  for x in [-2.76,0.0,2.76]:
   piece(group,"Bld_Buttress_Pillar_01",Vector3(x,1.26,0),Vector3(0.52,2.52,0.62))
  for side in [-1,1]:
   var offset := 1.35 if id in ["WallN","LongE"] else -1.35
   piece(group,"Env_Vine_01",Vector3(side*offset,1.62,side*0.26),Vector3(2.4,1.73,0.09),0 if side>0 else 180)
   piece(group,"Env_Vine_Draped_01",Vector3(-side*offset,2.01,side*0.25),Vector3(2.55,1.04,0.19),0 if side>0 else 180)
  return
 if id in ["LowNW","LowSE","SideSW"]:
  for side in [-1,1]:
   piece(group,"Env_Vine_Draped_02",Vector3(0,0.9,side*0.28),Vector3(2.4,0.65,0.16),0 if side>0 else 180)
  return
 if id not in ["BlockMidW","BlockMidE","BlockNW","BlockSE","Mid","SideSE","LowNE","LowSW"]: return
 for old in group.get_children(): old.hide()
 match id:
  "BlockMidW","BlockMidE":
   # Split rock outcrops in place of identical stacked crates.
   var flip := 1.0 if id=="BlockMidW" else -1.0
   piece(group,"Env_Rock_02",Vector3(0,0.56,0),Vector3(2.05,1.32,2.04),23*flip)
   piece(group,"Env_Rock_03",Vector3(-0.15*flip,1.24,0.04),Vector3(1.76,1.54,1.88),-15*flip)
   piece(group,"Env_Rock_01",Vector3(0.64*flip,0.87,-0.28),Vector3(0.78,1.75,1.38),33)
  "BlockNW","BlockSE":
   piece(group,"Prop_Gargoyle_Base_01",Vector3(0,0.56,0),Vector3(2,1.12,2))
   piece(group,"Prop_Gargoyle_01",Vector3(0,1.54,0),Vector3(1.98,1.08,1.75))
  "Mid","SideSE":
   piece(group,"Prop_Barricade_04" if id=="Mid" else "Prop_Barricade_03",Vector3(0,0.60,0),Vector3(3,1.2,0.65))
  "LowNE","LowSW":
   for i in 3:
    piece(group,"Prop_Tomb_Stone_0"+str(1+i),Vector3(i-1,0.58,0),Vector3(1,1.16,0.58))

# The existing arch has an open centre. Fit the matching pair of iron doors
# inside the pillars, without importing the second prefab''s frame or boxes.
func fit_doors(gate: MeshInstance3D) -> void:
 var prefab := load(SYNTY+"Prefabs/Building/SM_Bld_Gates_Cemetary_02.tscn") as PackedScene
 var donor := prefab.instantiate()
 var arch := gate.get_aabb()
 var width := arch.size.x*0.30
 for i in 2:
  var part := donor.get_node("SM_Bld_Gates_Cemetary_02_Door_0%d" % (i+1)) as MeshInstance3D
  var door := MeshInstance3D.new()
  door.mesh = part.mesh
  door.material_override = part.get_active_material(0)
  var box := door.get_aabb()
  var axes := Basis.from_scale(Vector3(width/box.size.x,3.15/box.size.y,1))
  var center := Vector3(arch.get_center().x+(i-0.5)*width,1.58,arch.get_center().z)
  door.transform = Transform3D(axes,center-axes*box.get_center())
  gate.add_child(door)
 donor.free()

# ArenaMatch bakes navigation after child _ready. Keep the original inactive
# boxes as spacing guides for TacticalWorld.BuildCoverPoints and plant_edges.
# Layer 3 is queried by weapons and AI only. Leave walking and the navmesh
# on the fitted geometry. Low cover protects a 1.20 m capsule even when a
# standing muzzle (1.40 m) fires downwards at the top of the head.
const SHOT_COVER := 4
const MIN_SHIELD_HEIGHT := 1.37

func shield_cover(guide: CollisionShape3D) -> void:
 var size := (guide.shape as BoxShape3D).size
 var height := maxf(size.y,MIN_SHIELD_HEIGHT)
 var shield := StaticBody3D.new()
 shield.name = "Shield_"+String(guide.get_parent().name)
 shield.collision_layer = SHOT_COVER
 shield.collision_mask = 0
 var box := BoxShape3D.new()
 box.size = Vector3(size.x,height,size.z)
 var shape := CollisionShape3D.new()
 shape.shape = box
 shield.add_child(shape)
 add_child(shield)
 shield.global_transform = guide.global_transform
 shield.global_position.y += (height-size.y)*0.5

func build_collisions() -> void:
 for group: Node3D in decor.get_node("Cover").get_children():
  var body := region.get_node(NodePath(group.name)) as StaticBody3D
  shield_cover(body.get_node("Shape"))
  if add_surface(body,group):
   body.get_node("Shape").disabled = true

 var sides := ["BorderS","BorderE","BorderN","BorderW"]
 for i in sides.size():
  var body := region.get_node(sides[i]) as StaticBody3D
  var side := decor.get_node("Border/Side%d" % i) as Node3D
  if add_surface(body,side):
   body.get_node("Shape").disabled = true
 for gate in decor.get_node("Border").get_children():
  if gate.name.begins_with("Bld_Gates"):
   add_surface(region.get_node("BorderS"),gate)

 for torch: Node3D in decor.get_node("Torches").get_children():
  var stand := StaticBody3D.new()
  stand.name = torch.name
  region.add_child(stand)
  stand.global_transform = torch.global_transform
  add_surface(stand,torch)

# Build one static triangle surface per object in body space. Ignore cosmetic
# foliage, fire and the hidden meshes replaced by detail_cover.
func add_surface(body: StaticBody3D, source: Node3D) -> bool:
 var faces := PackedVector3Array()
 var inverse := body.global_transform.affine_inverse()
 var parts := source.find_children("*","MeshInstance3D",true,false)
 if source is MeshInstance3D: parts.append(source)
 for part: MeshInstance3D in parts:
  if not part.is_visible_in_tree() or not part.mesh: continue
  if part.name == "Flame" or part.name.contains("Vine"): continue
  var local := inverse * part.global_transform
  faces.append_array(local * part.mesh.get_faces())
 if faces.is_empty():
  push_error("No collision surface for "+String(source.name))
  return false
 var surface := ConcavePolygonShape3D.new()
 surface.backface_collision = true
 surface.set_faces(faces)
 var collider := CollisionShape3D.new()
 collider.name = String(source.name)+"Surface"
 collider.shape = surface
 body.add_child(collider)
 return true
