extends Node3D
## Standalone fitting room. Original Synty scenes use two different T-pose rigs.
const ROOT := "res://assets/Synty/PolygonDarkFantasy/"
const HEROES := {
 "Охотник":"Hunter_Male", "Охотница":"Hunter_Female", "Чумной доктор":"PlagueDoctor",
 "Тёмный лорд":"DarkLord_Male", "Ведьма":"Witch_Female", "Жрица":"Priest_Female",
 "Могильщик":"Gravedigger_Male", "Демон":"Demon_Male", "Большой демон":"Demon",
 "Горгулья":"Gargoyle", "Скелет":"Skeleton", "Скелет с плотью":"Skeleton_Flesh",
 "Лёгкая броня":"Skeleton_LightArmor", "Тяжёлая броня":"Skeleton_HeavyArmor",
 "Скелет-стрелок":"Skeleton_Ranger"
}
const ITEMS := {
 "Без оружия":"", "Арбалет":"Crossbow_01", "Меч I":"Sword_01", "Меч II":"Sword_02",
 "Меч III":"Sword_03", "Топор I":"Axe_01", "Топор II":"Axe_02", "Булава I":"Mace_01",
 "Булава II":"Mace_02", "Молот":"Hammer_01", "Тесак":"Cleaver_01",
 "Алебарда I":"Halberd_01", "Алебарда II":"Halberd_02", "Древковое":"Polearm_01",
 "Посох":"Staff_01", "Крест":"Cross_01", "Коса":"Scythe_01", "Серп":"Sickle_01",
 "Вилы":"Pitchfork_01", "Лопата":"Shovel_01", "Ножны":"Sheath_01",
 "Болт":"Crossbow_01_Arrow_01", "Арбалет • Rigged":"Crossbow_01_Rigged"
}
const GOLD := Color("ebc78a")
var hero := OptionButton.new()
var weapon := OptionButton.new()
var shield := CheckButton.new()
var spin := CheckButton.new()
var stage := Node3D.new()
var cam := Camera3D.new()
var current_scene: PackedScene
var model: Node3D
var rig: Skeleton3D
var big := false
var zoom := 1.0
var lift := 0.0
var pitch := 0.11
var height := 2.7
var column := VBoxContainer.new()
var panel := PanelContainer.new()

func _ready():
 add_child(stage)
 add_child(cam)
 var env := Environment.new()
 env.background_mode = Environment.BG_COLOR
 env.background_color = Color("202936")
 env.ambient_light_source = Environment.AMBIENT_SOURCE_COLOR
 env.ambient_light_color = Color("d2dafa")
 env.ambient_light_energy = 0.58
 cam.environment = env
 cam.fov = 31
 light(Vector3(-37,-34,0), Color("fff0d6"), 1.0)
 light(Vector3(-32,145,0), Color("a6cfff"), 1.1)
 disc(1.05,0.12,-0.08,Color("344055"))
 disc(1.055,0.012,-0.035,Color("bd9156"))
 disc(0.99,0.02,-0.01,Color("29323e"))
 ui()
 get_viewport().size_changed.connect(frame)
 reset_view()
 dress()

func light(angle: Vector3, color: Color, power: float):
 var sun := DirectionalLight3D.new()
 sun.rotation_degrees = angle
 sun.light_color = color
 sun.light_energy = power
 sun.shadow_enabled = true
 add_child(sun)

func disc(radius: float, thickness: float, y: float, color: Color):
 var node := MeshInstance3D.new()
 var mesh := CylinderMesh.new()
 mesh.top_radius = radius
 mesh.bottom_radius = radius
 mesh.height = thickness
 mesh.radial_segments = 48
 var mat := StandardMaterial3D.new()
 mat.albedo_color = color
 mesh.material = mat
 node.mesh = mesh
 node.position.y = y
 add_child(node)

func label(title: String, size: int, color: Color):
 var l := Label.new()
 l.text = title
 l.add_theme_color_override("font_color",color)
 l.add_theme_font_size_override("font_size",size)
 column.add_child(l)

func ui():
 var layer := CanvasLayer.new()
 add_child(layer)
 layer.add_child(panel)
 panel.set_anchors_and_offsets_preset(Control.PRESET_LEFT_WIDE)
 panel.offset_right = 314
 var bg := StyleBoxFlat.new()
 bg.bg_color = Color("121924")
 bg.border_color = Color("4a5361")
 bg.border_width_right = 1
 bg.set_content_margin_all(20)
 panel.add_theme_stylebox_override("panel",bg)
 var scroll := ScrollContainer.new()
 panel.add_child(scroll)
 scroll.horizontal_scroll_mode = ScrollContainer.SCROLL_MODE_DISABLED
 scroll.add_child(column)
 column.size_flags_horizontal = Control.SIZE_EXPAND_FILL
 column.add_theme_constant_override("separation",12)
 label("D A R K   F A N T A S Y",13,GOLD)
 label("Оружейная",30,Color.WHITE)
 column.add_child(HSeparator.new())
 picker("ПЕРСОНАЖ",hero,HEROES)
 picker("ОРУЖИЕ",weapon,ITEMS)
 weapon.select(1)
 shield.text = "Щит в левой руке"
 shield.toggled.connect(func(_v): dress())
 column.add_child(shield)
 spin.text = "Автовращение"
 column.add_child(spin)
 var reset := Button.new()
 reset.text = "Сбросить ракурс   ·   R"
 reset.custom_minimum_size.y = 38
 reset.pressed.connect(reset_view)
 column.add_child(reset)
 column.add_child(HSeparator.new())
 label("ЛКМ    Вращать\nПКМ    Смещать по высоте\nКолесо    Масштаб\n←  →    Персонаж\n↑  ↓    Оружие",15,Color("afbed1"))

func picker(title: String, box: OptionButton, options: Dictionary):
 label(title+"   /   "+str(options.size()),13,GOLD)
 var row := HBoxContainer.new()
 column.add_child(row)
 for direction in [-1,1]:
  var button := Button.new()
  button.text = "‹" if direction < 0 else "›"
  button.add_theme_font_size_override("font_size",24)
  button.custom_minimum_size = Vector2(34,42)
  button.pressed.connect(cycle.bind(box,direction))
  row.add_child(button)
  if direction < 0:
   row.add_child(box)
 for title_text in options:
  box.add_item(title_text)
 box.fit_to_longest_item = false
 box.size_flags_horizontal = Control.SIZE_EXPAND_FILL
 box.get_popup().max_size.y = 460
 box.item_selected.connect(func(_idx): dress())

func cycle(box: OptionButton, step: int):
 box.select(posmod(box.selected+step,box.item_count))
 dress()

func reset_view():
 stage.rotation.y = 0.35
 zoom = 1
 pitch = 0.11
 lift = 0
 spin.button_pressed = false
 frame()

func frame():
 var size := get_viewport().get_visible_rect().size
 var span := height * maxf(1,0.86 * size.y / maxf(1,size.x-panel.size.x)) / zoom
 var focus := Vector3(0,height*0.415+lift,0)
 cam.look_at_from_position(focus+Vector3(0,sin(pitch),cos(pitch))*span/(2*tan(deg_to_rad(cam.fov/2))),focus)
 cam.h_offset = -panel.size.x*0.5*span/size.y

func _process(delta):
 if spin.button_pressed:
  stage.rotate_y(delta*0.55)

func _input(e):
 if e is InputEventKey and e.pressed and not e.echo:
  if hero.get_popup().visible or weapon.get_popup().visible: return
  match e.physical_keycode:
   KEY_LEFT: cycle(hero,-1)
   KEY_RIGHT: cycle(hero,1)
   KEY_UP: cycle(weapon,-1)
   KEY_DOWN: cycle(weapon,1)
   KEY_R: reset_view()
   _: return
  get_viewport().set_input_as_handled()

func _unhandled_input(e):
 if e is InputEventMouseMotion:
  if e.button_mask & MOUSE_BUTTON_MASK_LEFT:
   stage.rotate_y(e.relative.x*0.012)
   pitch = clampf(pitch+e.relative.y*0.007,-0.4,1.3)
  elif e.button_mask & MOUSE_BUTTON_MASK_RIGHT:
   lift = clampf(lift+e.relative.y*0.004/zoom,-1.5,1.5)
  else: return
 elif e is InputEventMouseButton and e.pressed:
  if e.button_index == MOUSE_BUTTON_WHEEL_UP: zoom = minf(zoom*1.12,4)
  elif e.button_index == MOUSE_BUTTON_WHEEL_DOWN: zoom = maxf(zoom/1.12,0.5)
  else: return
 else: return
 frame()

func dress():
 var id: String = HEROES[hero.text]
 var item: String = ITEMS[weapon.text]
 var bow := item.begins_with("Crossbow") and not item.contains("Arrow")
 shield.disabled = bow
 shield.text = "Обе руки заняты" if bow else "Щит в левой руке"
 if model: model.free()
 current_scene = load(ROOT+"Prefabs/Characters/SM_Chr_"+id+"_01.tscn")
 model = current_scene.instantiate()
 stage.add_child(model)
 rig = model.find_children("*","Skeleton3D",true,false)[0]
 big = rig.find_bone("RightHand") >= 0
 var k := 1.45 if big else 1.0
 var origin := Vector3(0,1.39,-0.04)
 var forward := Vector3.BACK.rotated(Vector3.UP,0.5 if bow else -0.25)
 var side := Vector3.UP.cross(forward)
 var grip := origin + Vector3(-0.11,-0.24,0.32)*k
 var offhand := origin + Vector3(0.35,-0.36,0.30)*k
 var hand_basis := Basis(-forward,-side,Vector3.UP)
 var left_basis := Basis(Vector3.BACK,Vector3.RIGHT,Vector3.UP)
 var scale_factor := 1.22 if big else 1.0
 var equipment := Basis.IDENTITY
 if bow:
  equipment = Basis(side,Vector3.UP,forward)
  offhand = grip + (forward*0.26+Vector3.UP*0.075)*scale_factor
  left_basis = Basis(-side,Vector3.DOWN,forward)
 else:
  grip = origin + Vector3(-0.39,-0.39,0.32)*k
  var tilt := 0.18 if item in ["Staff_01","Polearm_01","Halberd_01","Pitchfork_01"] else 0.45
  hand_basis = hand_basis.rotated(side,tilt)
  equipment = Basis(side,Vector3.UP,forward).rotated(side,tilt)
  if item in ["Axe_01","Halberd_01","Halberd_02","Cleaver_01","Scythe_01","Sickle_01"]:
   equipment = equipment * Basis(Vector3.UP,PI/2)
  if item.contains("Arrow"): equipment = equipment * Basis(Vector3.RIGHT,-PI/2)
 
 var right := pose_arm(true,grip,hand_basis,item!="")
 var left := pose_arm(false,offhand,left_basis,bow or shield.button_pressed)
 height = 3.65 if big else 2.7
 if item!="":
  var offset := Vector3.UP*0.075 if bow else Vector3.ZERO
  if item=="Sheath_01": offset.y = -0.24
  var mesh := attach(item,right,equipment,grip+equipment*offset*scale_factor,scale_factor)
  height = maxf(height, (grip.y+(mesh.get_aabb().end.y+offset.y)*scale_factor+0.25)*1.12)
 if shield.button_pressed and not bow:
  attach("Shield_01",left,Basis(Vector3.UP,0.48),offhand,scale_factor)
 frame()

func attach(item: String, bone: int, axes: Basis, point: Vector3, factor: float) -> MeshInstance3D:
 var holder := BoneAttachment3D.new()
 rig.add_child(holder)
 holder.bone_idx = bone
 var node := MeshInstance3D.new()
 node.mesh = load(ROOT+"Models/extracted/SM_Wep_"+item+".res")
 node.material_override = load(ROOT+"Materials/Alts/PolygonDarkFantasy_01_A_mat.tres")
 holder.add_child(node)
 node.transform = rig.get_bone_global_pose(bone).affine_inverse()*Transform3D(axes.scaled(Vector3.ONE*factor),point)
 return node

func pos(i: int) -> Vector3:
 return rig.get_bone_global_pose(i).origin

func aim(i: int, child: int, direction: Vector3):
 var t := rig.get_bone_global_pose(i)
 t.basis = Basis(Quaternion(t.origin.direction_to(pos(child)),direction.normalized()))*t.basis
 rig.set_bone_global_pose(i,t)

# Map the original T-pose palm into the grip frame, then solve the elbow triangle.
func pose_arm(right: bool, grip: Vector3, rotation: Basis, closed: bool) -> int:
 var suffix := "_R" if right else "_L"
 var prefix := "Right" if right else "Left"
 var upper := rig.find_bone(prefix+"UpperArm" if big else "Shoulder"+suffix)
 var lower := rig.find_bone(prefix+"LowerArm" if big else "Elbow"+suffix)
 var hand := rig.find_bone(prefix+"Hand" if big else "Hand"+suffix)
 var sign_x := -1.0 if right else 1.0
 var k := 1.5 if big else 1.0
 var wrist := grip-rotation*Vector3(sign_x*0.10,-0.036,0)*k
 var rest := rig.get_bone_global_pose(hand).basis
 var start := pos(upper)
 var a := start.distance_to(pos(lower))
 var b := pos(lower).distance_to(pos(hand))
 var axis := start.direction_to(wrist)
 var d := clampf(start.distance_to(wrist),absf(a-b)+0.001,a+b-0.001)
 var along := (a*a-b*b+d*d)/(2*d)
 var pole := Vector3(sign_x*0.6,-1,-0.45).slide(axis).normalized()
 var joint := start+axis*along+pole*sqrt(maxf(0,a*a-along*along))
 aim(upper,lower,joint-start)
 aim(lower,hand,start+axis*d-joint)
 rig.set_bone_global_pose(hand,Transform3D(rotation*rest,pos(hand)))
 if closed:
  for index in [true,false]:
   var finger := "IndexFinger" if index else "Finger"
   var digit := "Index" if index else "Middle"
   for j in 3:
    var name_part: String = ["Proximal","Intermediate","Distal"][j]
    var bone := rig.find_bone(prefix+digit+name_part if big else finger+"_0"+str(j+1)+suffix)
    var child := rig.get_bone_children(bone)[0]
    var angle: float = [1.02,2.18,3.04][j]
    aim(bone,child,rotation*Vector3(sign_x*cos(angle),-sin(angle),0))
 return hand

