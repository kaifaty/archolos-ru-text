const $ = id => document.getElementById(id);
const player = new Audio();
let active, frame;
function stop() {
  cancelAnimationFrame(frame);
  player.pause();
  active?.classList.remove('active');
  active?.querySelectorAll('i').forEach(bar => bar.classList.remove('lit'));
  active = null;
}
function draw() {
  if (!active) return;
  const bars = active.querySelectorAll('i');
  bars.forEach((bar,i) => bar.classList.toggle('lit', i/bars.length < player.currentTime/player.duration));
  frame = requestAnimationFrame(draw);
}
player.onended = stop;
document.querySelectorAll('.play').forEach(link => link.onclick = async event => {
  if (event.ctrlKey || event.metaKey || event.shiftKey) return;
  event.preventDefault();
  const same = active === link;
  stop();
  if (same) return;
  $('status').textContent = '';
  active = link;
  link.classList.add('active');
  player.src = link.href;
  try {
    await player.play();
    if (active === link) draw();
  } catch (e) {
    if (e.name !== 'AbortError' && active === link) {
      stop();
      $('status').textContent = 'Не удалось воспроизвести запись. Проверьте соединение и попробуйте ещё раз.';
    }
  }
});
document.addEventListener('keydown', e => { if(e.key === 'Escape') stop(); });
window.addEventListener('pagehide',stop);
const hints = {
  original:'Исходный вид игры без GD3D11.',
  sk9:'SK9 добавляет динамические тени и увеличивает дальность прорисовки.',
  stable:'Стабильный выпуск Kirides для DX11. Попробуйте его при сбоях SK9.',
  nightly:'Тестовая версия Kirides для DX11 с последними изменениями. Возможны ошибки.',
  dx12:'Тестовая версия Kirides для DirectX 12. Обратите внимание на яркость неба и стен.',
  aces:'В режиме ACES Fitted светлые участки приглушены. Свечение и солнечные лучи отключены.'
};
function render() {
  const scene = $('scene');
  ['left','right'].forEach((side,i) => {
    const mode = $(side);
    const img = $('compare').querySelectorAll('img')[1-i];
    img.src = 'media/'+mode.value+'-'+scene.value+'.webp';
    img.alt = scene.selectedOptions[0].text+' · '+mode.selectedOptions[0].text;
  });
  $('hint').textContent = $('left').value === $('right').value ? 'Для сравнения выберите разные режимы.' : hints[$('right').value];
  $('compare').style.setProperty('--pos',$('split').value+'%');
}
document.querySelectorAll('select').forEach(select => select.onchange=render);
$('split').oninput = () => $('compare').style.setProperty('--pos',$('split').value+'%');
render();
