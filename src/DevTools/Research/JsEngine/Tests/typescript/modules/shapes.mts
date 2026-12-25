export interface Shape { kind: Kind; r: number } export type Radius = number & { __r: 1 }; export type OnlyType = string; export let unusedValue: number = 1;
export enum Kind { None, Round } export const enum Flag { Off, On } export abstract class Base implements Shape { abstract kind: Kind; constructor(public readonly r: Radius) { } } export class Circle extends Base { kind = Kind.Round; }
export function area(s: Shape): number; export function area(s: Shape, k?: number): number { return 3 * s.r ** 2; } export namespace Geo { export let count = 1; export function bump(): void { count++; } export namespace Inner { export const v = 'inner'; } }
export default class Named<T = {}> { declare x: T; static s = 's'; } export declare const nowhere: number;
