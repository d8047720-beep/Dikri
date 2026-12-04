'use strict';

const runningMotion = new WeakMap();
const activeMotion = new Set();
const visibilityVersion = new WeakMap();
const motionPreference = window.matchMedia('(prefers-reduced-motion: reduce)');
let appReduceMotion = false;
const prefersMotion = () => !motionPreference.matches && !appReduceMotion;
function setAppMotion(reduced) {
  appReduceMotion = !!reduced;
  if (!prefersMotion()) for (const animation of activeMotion) animation.cancel();
}
motionPreference.addEventListener('change', () => { if (motionPreference.matches) for (const animation of activeMotion) animation.cancel(); });

function softMotion(node, frames, options = {}) {
  runningMotion.get(node)?.cancel();
  if (!prefersMotion() || !node.animate) return Promise.resolve();
  const animation = node.animate(frames, { duration: 210, easing: 'cubic-bezier(.22,1,.36,1)', ...options });
  runningMotion.set(node, animation);
  activeMotion.add(animation);
  return animation.finished.catch(() => {}).finally(() => {
    activeMotion.delete(animation);
    if (runningMotion.get(node) === animation) runningMotion.delete(node);
  });
}

function showAnimated(node, visible, { x = 0, y = 6 } = {}) {
  const version = (visibilityVersion.get(node) || 0) + 1;
  visibilityVersion.set(node, version);
  if (!visible && node.hidden) return Promise.resolve();
  node.hidden = false;
  node.inert = !visible;
  const offset = `translate(${x}px, ${y}px)`;
  const frames = visible ? [{ opacity: 0, transform: offset }, { opacity: 1, transform: 'none' }] :
    [{ opacity: 1, transform: 'none' }, { opacity: 0, transform: offset }];
  return softMotion(node, frames, { duration: visible ? 210 : 145 }).then(() => {
    if (visibilityVersion.get(node) !== version) return;
    node.hidden = !visible;
    node.inert = false;
  });
}
