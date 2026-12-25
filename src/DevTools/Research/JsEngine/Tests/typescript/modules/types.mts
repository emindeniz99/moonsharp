export interface Thing { a: number } export type { Shape } from "./shapes.mts"; declare global { interface Array<T> { extra: T } } export {};
